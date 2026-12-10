using CampusEvents.Data;
using CampusEvents.Models;
using CampusEvents.Security;
using CampusEvents.Services;
using Microsoft.AspNetCore.HttpLogging;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
	?? throw new InvalidOperationException("Connection string 'DefaultConnection' was not found.");

builder.Services.AddDbContext<ApplicationDbContext>(options => options.UseSqlServer(connectionString));

builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
	options.User.RequireUniqueEmail = true;
	options.Password.RequiredLength = 8;
	options.Password.RequireDigit = true;
	options.Password.RequireLowercase = true;
	options.Password.RequireUppercase = true;
	options.Password.RequireNonAlphanumeric = false;
	options.SignIn.RequireConfirmedAccount = false;
})
.AddEntityFrameworkStores<ApplicationDbContext>();

builder.Services.ConfigureApplicationCookie(options =>
{
	options.LoginPath = "/Account/Login";
	options.AccessDeniedPath = "/Account/AccessDenied";
});

builder.Services.AddScoped<RegistrationService>();

// Lesson 9: bounded abuse prevention for the two anonymous account-form POSTs.
builder.Services.Configure<AccountRateLimitOptions>(builder.Configuration.GetSection(AccountRateLimitOptions.SectionName));
builder.Services.AddRateLimiter(options =>
{
	options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

	options.AddPolicy(AccountRateLimitOptions.PolicyName, context =>
	{
		// Options are resolved per request so the host's final configuration (including test hosts) applies.
		var budget = context.RequestServices.GetRequiredService<IOptions<AccountRateLimitOptions>>().Value;

		// Path gives Login and account creation separate budgets. The remote address comes from the
		// connection only; client-supplied X-Forwarded-For is never trusted here.
		return RateLimitPartition.GetFixedWindowLimiter(
			partitionKey: $"{context.Request.Path.Value?.ToLowerInvariant()}:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}",
			factory: _ => new FixedWindowRateLimiterOptions
			{
				PermitLimit = budget.PermitLimit,
				Window = TimeSpan.FromSeconds(budget.WindowSeconds),
				QueueLimit = 0,
				AutoReplenishment = true
			});
	});

	options.OnRejected = async (context, cancellationToken) =>
	{
		context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
		if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
		{
			context.HttpContext.Response.Headers["Retry-After"] =
				Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();
		}
		await context.HttpContext.Response.WriteAsync(
			"Too many attempts. Please try again later.", cancellationToken);
	};
});

// Lesson 9: metadata-only HTTP logging. The explicit allowlist excludes query strings, headers,
// cookies, request/response bodies, form fields and passwords.
builder.Services.AddHttpLogging(options =>
{
	options.LoggingFields =
		HttpLoggingFields.RequestMethod |
		HttpLoggingFields.RequestPath |
		HttpLoggingFields.ResponseStatusCode |
		HttpLoggingFields.Duration;
	options.CombineLogs = true;
});

var app = builder.Build();

// Lesson 10: operator-run production Administrator bootstrap (no HTTP endpoint). Runs and exits
// before the web pipeline starts; see Security/AdministratorBootstrap.cs and docs/Operations-SOP.md.
if (AdministratorBootstrap.IsRequested(args))
{
	var bootstrapLogger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("CampusEvents.AdministratorBootstrap");
	return await AdministratorBootstrap.RunAsync(app.Services, app.Configuration, bootstrapLogger);
}

// Before the exception handler and rate limiter so the final 500/429 status is observed.
// No forwarded-header processing is configured; a host-approved trusted proxy would go before this.
app.UseHttpLogging();

if (!app.Environment.IsDevelopment())
{
	app.UseExceptionHandler("/Home/Error");
	app.UseHsts();
}

app.UseHttpsRedirection();
// Lesson 9 static-asset review: UseStaticFiles() was removed. It served wwwroot files ahead of the
// MapStaticAssets() endpoints, bypassing their precompressed (br/gzip) and cache-header delivery.
// Every wwwroot file is a build-discovered asset, so no additional file-serving requirement remains.
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();
app.MapControllerRoute(name: "default", pattern: "{controller=Home}/{action=Index}/{id?}").WithStaticAssets();

if (app.Environment.IsDevelopment())
{
	using var scope = app.Services.CreateScope();
	var services = scope.ServiceProvider;
	var context = services.GetRequiredService<ApplicationDbContext>();
	await DbInitializer.SeedAsync(context, services.GetRequiredService<TimeProvider>());
	await IdentitySeedData.SeedAsync(services, builder.Configuration);
}

app.Run();
return 0;

// Allows the existing integration-test project to host the real application.
public partial class Program { }
