namespace CampusEvents.Security;

/// <summary>
/// Fixed-window budget for the anonymous account-form POSTs (Login and account creation).
/// The defaults are the Lesson 9 lab values (5 POSTs per minute per path and remote address);
/// a production budget is an operator decision recorded in docs/Production-Readiness.md.
/// </summary>
public class AccountRateLimitOptions
{
	public const string SectionName = "RateLimiting:AccountPost";
	public const string PolicyName = "account-post";

	public int PermitLimit { get; set; } = 5;

	public int WindowSeconds { get; set; } = 60;
}
