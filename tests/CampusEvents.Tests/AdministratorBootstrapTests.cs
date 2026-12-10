using System.Net;
using System.Text.RegularExpressions;
using CampusEvents.Data;
using CampusEvents.Models;
using CampusEvents.Security;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Xunit;

namespace CampusEvents.Tests;

/// <summary>
/// Lesson 10: the operator-run production Administrator bootstrap against a real migrated database
/// that, like a fresh Azure SQL database, has no roles and no accounts.
/// </summary>
public class AdministratorBootstrapTests
{
	private const string AdminEmail = "ops-admin@example.test";
	private const string AdminPassword = "BootstrapPassword1";

	private static WebApplicationFactory<Program> CreateHost(IsolatedSqlServerDatabase database)
	{
		return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
		{
			builder.UseEnvironment("Production");
			builder.UseSetting("ConnectionStrings:DefaultConnection", database.ConnectionString);
			builder.UseSetting("RateLimiting:AccountPost:PermitLimit", "1000");
			string solutionRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
			builder.UseContentRoot(Path.Combine(solutionRoot, "src", "CampusEvents"));
			builder.ConfigureTestServices(services =>
			{
				services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
				services.RemoveAll<ApplicationDbContext>();
				services.AddDbContext<ApplicationDbContext>(options => options.UseSqlServer(database.ConnectionString));
			});
		});
	}

	private static IConfiguration Settings(string? email, string? password, string? displayName = null) =>
		new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
		{
			[$"{AdministratorBootstrap.SectionName}:Email"] = email,
			[$"{AdministratorBootstrap.SectionName}:Password"] = password,
			[$"{AdministratorBootstrap.SectionName}:DisplayName"] = displayName
		}).Build();

	private static async Task<int> RunAsync(WebApplicationFactory<Program> host, IConfiguration settings, CapturingLoggerProvider logs)
	{
		using var factory = LoggerFactory.Create(logging => logging.AddProvider(logs));
		return await AdministratorBootstrap.RunAsync(host.Services, settings, factory.CreateLogger("bootstrap"));
	}

	private static async Task<(int Users, int Roles, int UserRoles)> CountsAsync(IsolatedSqlServerDatabase database)
	{
		await using var context = database.CreateContext();
		return (await context.Users.CountAsync(), await context.Roles.CountAsync(), await context.UserRoles.CountAsync());
	}

	[Fact]
	public async Task FreshDatabase_CreatesRolesAndAdministrator_WhoCanSignInAndReachOversight()
	{
		await using var database = await IsolatedSqlServerDatabase.CreateAsync();
		await using var host = CreateHost(database);
		var logs = new CapturingLoggerProvider();
		Assert.Equal((0, 0, 0), await CountsAsync(database));

		Assert.Equal(AdministratorBootstrap.Succeeded,
			await RunAsync(host, Settings(AdminEmail, AdminPassword, "Operations Administrator"), logs));

		using (var scope = host.Services.CreateScope())
		{
			var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
			var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
			Assert.True(await roles.RoleExistsAsync(RoleNames.Administrator));
			Assert.True(await roles.RoleExistsAsync(RoleNames.Organizer));
			var admin = await users.FindByEmailAsync(AdminEmail);
			Assert.NotNull(admin);
			Assert.Equal("Operations Administrator", admin.DisplayName);
			Assert.Equal([RoleNames.Administrator], await users.GetRolesAsync(admin));
		}

		// The account works through the real login form and reaches the Administrator-only oversight list.
		using var browser = host.CreateClient(new WebApplicationFactoryClientOptions
		{
			AllowAutoRedirect = false, HandleCookies = true, BaseAddress = new Uri("https://localhost")
		});
		var form = await browser.GetStringAsync("/Account/Login");
		var tokenInput = Regex.Matches(form, @"<input\b[^>]*>").Select(match => match.Value)
			.Single(input => input.Contains("name=\"__RequestVerificationToken\""));
		var token = Regex.Match(tokenInput, "value=\"([^\"]+)\"").Groups[1].Value;
		Assert.NotEmpty(token);
		using var login = await browser.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
		{
			["Email"] = AdminEmail, ["Password"] = AdminPassword, ["__RequestVerificationToken"] = token
		}));
		Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
		using var oversight = await browser.GetAsync("/Admin/Events");
		Assert.Equal(HttpStatusCode.OK, oversight.StatusCode);

		// Logs carry the user id and outcome only, never the email or password.
		var security = Assert.Single(logs.SecurityEvents);
		Assert.Equal("Created", security.State["Outcome"]);
		Assert.All(logs.Entries, entry =>
		{
			Assert.DoesNotContain(AdminEmail, entry.Message, StringComparison.OrdinalIgnoreCase);
			Assert.DoesNotContain(AdminPassword, entry.Message, StringComparison.Ordinal);
		});
	}

	[Fact]
	public async Task SecondRun_IsIdempotent_AndNeverChangesTheExistingPassword()
	{
		await using var database = await IsolatedSqlServerDatabase.CreateAsync();
		await using var host = CreateHost(database);
		var logs = new CapturingLoggerProvider();
		Assert.Equal(0, await RunAsync(host, Settings(AdminEmail, AdminPassword), logs));
		var afterFirst = await CountsAsync(database);

		Assert.Equal(0, await RunAsync(host, Settings(AdminEmail, "DifferentPassword9"), logs));

		Assert.Equal(afterFirst, await CountsAsync(database));
		using var scope = host.Services.CreateScope();
		var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
		var admin = await users.FindByEmailAsync(AdminEmail);
		Assert.True(await users.CheckPasswordAsync(admin!, AdminPassword));
		Assert.False(await users.CheckPasswordAsync(admin!, "DifferentPassword9"));
		Assert.Equal("AlreadyAdministrator", logs.SecurityEvents.Last().State["Outcome"]);
	}

	[Fact]
	public async Task ExistingParticipant_IsPromoted_WithoutAPassword()
	{
		await using var database = await IsolatedSqlServerDatabase.CreateAsync();
		await using var host = CreateHost(database);
		using (var scope = host.Services.CreateScope())
		{
			var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
			var created = await users.CreateAsync(
				new ApplicationUser { UserName = AdminEmail, Email = AdminEmail, DisplayName = "Existing" }, AdminPassword);
			Assert.True(created.Succeeded);
		}
		var logs = new CapturingLoggerProvider();

		Assert.Equal(0, await RunAsync(host, Settings(AdminEmail, password: null), logs));

		using var check = host.Services.CreateScope();
		var manager = check.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
		var admin = await manager.FindByEmailAsync(AdminEmail);
		Assert.True(await manager.IsInRoleAsync(admin!, RoleNames.Administrator));
		Assert.Equal("Existing", admin!.DisplayName);
		Assert.Equal("PromotedExisting", Assert.Single(logs.SecurityEvents).State["Outcome"]);
	}

	[Theory]
	[InlineData(null, AdminPassword, AdministratorBootstrap.ConfigurationMissing)]
	[InlineData(AdminEmail, null, AdministratorBootstrap.ConfigurationMissing)]
	[InlineData(AdminEmail, "short1A", AdministratorBootstrap.IdentityFailed)]
	[InlineData(AdminEmail, "nouppercase1", AdministratorBootstrap.IdentityFailed)]
	public async Task MissingOrWeakSettings_FailClosed_AndWriteNothing(string? email, string? password, int expected)
	{
		await using var database = await IsolatedSqlServerDatabase.CreateAsync();
		await using var host = CreateHost(database);
		var logs = new CapturingLoggerProvider();

		Assert.Equal(expected, await RunAsync(host, Settings(email, password), logs));

		// The transaction is rolled back: no roles, users or memberships remain, and nothing is logged as a success.
		Assert.Equal((0, 0, 0), await CountsAsync(database));
		Assert.Empty(logs.SecurityEvents);
		Assert.Contains(logs.Entries, entry => entry.Level == LogLevel.Error);
		if (password is not null)
		{
			Assert.All(logs.Entries, entry => Assert.DoesNotContain(password, entry.Message, StringComparison.Ordinal));
		}
	}

	[Fact]
	public void CommandIsRecognized_OnlyByItsExactName()
	{
		Assert.True(AdministratorBootstrap.IsRequested(["bootstrap-administrator"]));
		Assert.True(AdministratorBootstrap.IsRequested(["--environment", "Production", "BOOTSTRAP-ADMINISTRATOR"]));
		Assert.False(AdministratorBootstrap.IsRequested([]));
		Assert.False(AdministratorBootstrap.IsRequested(["bootstrap"]));
	}
}
