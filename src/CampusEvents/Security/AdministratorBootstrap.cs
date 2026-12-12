using CampusEvents.Data;
using CampusEvents.Models;
using CampusEvents.Services;
using Microsoft.AspNetCore.Identity;

namespace CampusEvents.Security;

/// <summary>
/// Lesson 10: production Administrator bootstrap. An operator runs it once as a command, never through HTTP:
/// <c>dotnet CampusEvents.dll bootstrap-administrator</c>.
/// The email, password and optional display name come from configuration (environment variables or user
/// secrets), never from command-line arguments, so they don't land in shell history or process listings.
/// It creates any missing Organizer/Administrator roles. If no account has the email, it creates one with the
/// supplied password; an existing account is promoted and its password left unchanged. Everything runs in one
/// transaction, so a failure leaves no partial account or role. Logs carry only the user id and an outcome,
/// never the email or password. The command needs only data read/write permissions, so it runs under the
/// limited runtime SQL user. The Development seeder is unrelated to this command and stays Development-only.
/// </summary>
public static class AdministratorBootstrap
{
	public const string CommandName = "bootstrap-administrator";
	public const string SectionName = "AdministratorBootstrap";
	public const int Succeeded = 0;
	public const int IdentityFailed = 1;
	public const int ConfigurationMissing = 2;
	private const string DefaultDisplayName = "CEMS Administrator";

	public static bool IsRequested(IEnumerable<string> args) =>
		args.Any(argument => string.Equals(argument, CommandName, StringComparison.OrdinalIgnoreCase));

	public static async Task<int> RunAsync(IServiceProvider services, IConfiguration configuration, ILogger logger)
	{
		var email = configuration[$"{SectionName}:Email"]?.Trim();
		var password = configuration[$"{SectionName}:Password"];
		var displayName = configuration[$"{SectionName}:DisplayName"]?.Trim();

		if (string.IsNullOrWhiteSpace(email))
		{
			logger.LogError("Administrator bootstrap refused: {Setting} is not configured.", $"{SectionName}:Email");
			return ConfigurationMissing;
		}

		using var scope = services.CreateScope();
		var scoped = scope.ServiceProvider;
		var context = scoped.GetRequiredService<ApplicationDbContext>();
		var userManager = scoped.GetRequiredService<UserManager<ApplicationUser>>();
		var roleManager = scoped.GetRequiredService<RoleManager<IdentityRole>>();

		await using var transaction = await context.Database.BeginTransactionAsync();

		foreach (var role in new[] { RoleNames.Administrator, RoleNames.Organizer })
		{
			if (!await roleManager.RoleExistsAsync(role)
				&& !Report(logger, await roleManager.CreateAsync(new IdentityRole(role)), $"creating role {role}"))
			{
				return IdentityFailed;
			}
		}

		var user = await userManager.FindByEmailAsync(email);
		string outcome;

		if (user is null)
		{
			if (string.IsNullOrEmpty(password))
			{
				logger.LogError("Administrator bootstrap refused: no account has the configured email and {Setting} is not configured.",
					$"{SectionName}:Password");
				return ConfigurationMissing;
			}

			user = new ApplicationUser
			{
				UserName = email,
				Email = email,
				DisplayName = string.IsNullOrWhiteSpace(displayName) ? DefaultDisplayName : displayName
			};

			if (!Report(logger, await userManager.CreateAsync(user, password), "creating the Administrator account"))
			{
				return IdentityFailed;
			}

			outcome = "Created";
		}
		else
		{
			outcome = "PromotedExisting";
		}

		if (await userManager.IsInRoleAsync(user, RoleNames.Administrator))
		{
			outcome = outcome == "Created" ? outcome : "AlreadyAdministrator";
		}
		else if (!Report(logger, await userManager.AddToRoleAsync(user, RoleNames.Administrator), "assigning the Administrator role"))
		{
			return IdentityFailed;
		}

		await transaction.CommitAsync();
		SecurityEvents.Record(logger, "AdministratorBootstrap", "operator-cli", "User", user.Id, outcome, "cli");
		return Succeeded;
	}

	private static bool Report(ILogger logger, IdentityResult result, string operation)
	{
		if (result.Succeeded)
		{
			return true;
		}

		// Identity error codes (for example PasswordTooShort, DuplicateUserName) carry no secret values.
		logger.LogError("Administrator bootstrap failed while {Operation}: {ErrorCodes}. No changes were committed.",
			operation, string.Join(", ", result.Errors.Select(error => error.Code)));
		return false;
	}
}
