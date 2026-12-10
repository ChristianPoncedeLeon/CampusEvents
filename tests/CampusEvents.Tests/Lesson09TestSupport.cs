using System.Collections.Concurrent;
using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace CampusEvents.Tests;

/// <summary>One captured log entry: category, event id, formatted text and structured state.</summary>
public sealed record CapturedLog(
	string Category, EventId EventId, LogLevel Level, string Message,
	IReadOnlyDictionary<string, string> State);

/// <summary>Restricted in-memory test sink standing in for an operator-approved log destination.</summary>
public sealed class CapturingLoggerProvider : ILoggerProvider
{
	private readonly ConcurrentQueue<CapturedLog> _entries = new();

	public IReadOnlyList<CapturedLog> Entries => _entries.ToArray();

	public IReadOnlyList<CapturedLog> HttpLogs => Entries
		.Where(entry => entry.Category == "Microsoft.AspNetCore.HttpLogging.HttpLoggingMiddleware").ToArray();

	public IReadOnlyList<CapturedLog> SecurityEvents => Entries
		.Where(entry => entry.EventId.Id == CampusEvents.Services.SecurityEvents.SecurityAction.Id).ToArray();

	public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, _entries);

	public void Dispose()
	{
	}

	private sealed class CapturingLogger(string category, ConcurrentQueue<CapturedLog> entries) : ILogger
	{
		public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
			Func<TState, Exception?, string> formatter)
		{
			var values = new Dictionary<string, string>();
			if (state is IEnumerable<KeyValuePair<string, object?>> pairs)
			{
				foreach (var pair in pairs)
				{
					values[pair.Key] = pair.Value?.ToString() ?? string.Empty;
				}
			}
			entries.Enqueue(new CapturedLog(category, eventId, logLevel, formatter(state, exception), values));
		}
	}
}

/// <summary>
/// Test-only stand-in for distinct client networks. Production code never reads this header and
/// never trusts client-supplied forwarding headers; only the test host installs this filter.
/// </summary>
public sealed class TestRemoteAddressStartupFilter : IStartupFilter
{
	public const string HeaderName = "X-Test-Remote-Address";

	public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
	{
		app.Use(async (context, nextMiddleware) =>
		{
			if (context.Request.Headers.TryGetValue(HeaderName, out var raw) && IPAddress.TryParse(raw, out var address))
			{
				context.Connection.RemoteIpAddress = address;
			}
			await nextMiddleware();
		});
		next(app);
	};
}

/// <summary>Test-only controlled unexpected fault, reachable only in the integration-test host.</summary>
[AllowAnonymous]
[Route("__test-only/fault")]
public sealed class TestOnlyFaultController : Controller
{
	public const string SecretDetail =
		"Server=fault-db;User ID=cems_fault;Password=FictionalFaultSecret!42";

	[HttpGet]
	public IActionResult Get() => throw new InvalidOperationException("Temporary Lesson 9 fault: " + SecretDetail);

	[HttpPost]
	[IgnoreAntiforgeryToken]
	public IActionResult Post() => throw new InvalidOperationException("Temporary Lesson 9 POST fault: " + SecretDetail);
}
