using Microsoft.Extensions.Logging;

namespace CampusEvents.Services;

/// <summary>
/// Bounded security-event convention (Lesson 9):
/// occurred_at_utc | actor_user_id | action | target_type | target_id | outcome | request_or_trace_id.
/// Callers pass only stable identifiers resolved on the server. Never pass names, email addresses,
/// rosters, passwords, cookies, tokens or connection details.
/// </summary>
public static class SecurityEvents
{
	public static readonly EventId SecurityAction = new(9001, "SecurityAction");

	public static void Record(ILogger logger, string action, string? actorId, string targetType,
		string targetId, string outcome, string traceId)
	{
		logger.LogInformation(SecurityAction,
			"Security action {Action} by {ActorId} on {TargetType}/{TargetId}: {Outcome}; trace {TraceId}; at {OccurredAtUtc:O}",
			action, actorId ?? "unknown", targetType, targetId, outcome, traceId, DateTimeOffset.UtcNow);
	}
}
