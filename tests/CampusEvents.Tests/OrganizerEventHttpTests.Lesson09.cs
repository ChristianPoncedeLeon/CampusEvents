using System.Data;
using System.Net;
using CampusEvents.Models;
using CampusEvents.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace CampusEvents.Tests;

// Lesson 9: hardening, cross-workflow interleavings, abuse prevention and diagnostics.
public partial class OrganizerEventHttpTests
{
	private const string PartitionA = "203.0.113.10";
	private const string PartitionB = "198.51.100.20";

	private static Dictionary<string, string?> Budget(int permits, int windowSeconds) => new()
	{
		["RateLimiting:AccountPost:PermitLimit"] = permits.ToString(),
		["RateLimiting:AccountPost:WindowSeconds"] = windowSeconds.ToString()
	};

	private static HttpClient PartitionBrowser(WebApplicationFactory<Program> host, string address)
	{
		var browser = Browser(host);
		browser.DefaultRequestHeaders.Add(TestRemoteAddressStartupFilter.HeaderName, address);
		return browser;
	}

	private static async Task<HttpResponseMessage> LoginPostAsync(HttpClient browser, string email, string password)
	{
		var token = await FormTokenAsync(browser, "/Account/Login");
		return await SendFormAsync(browser, "/Account/Login", new Dictionary<string, string>
		{
			["Email"] = email, ["Password"] = password, ["__RequestVerificationToken"] = token
		});
	}

	private static async Task<HttpResponseMessage> RegisterAccountPostAsync(HttpClient browser, string email)
	{
		var token = await FormTokenAsync(browser, "/Account/Register");
		return await SendFormAsync(browser, "/Account/Register", new Dictionary<string, string>
		{
			["DisplayName"] = "Limiter Test", ["Email"] = email, ["Password"] = Password,
			["ConfirmPassword"] = Password, ["__RequestVerificationToken"] = token
		});
	}

	private static async Task<string> UserIdAsync(IsolatedSqlServerDatabase database, string email)
	{
		await using var db = database.CreateContext();
		return await db.Users.Where(user => user.Email == email).Select(user => user.Id).SingleAsync();
	}

	private static async Task<int> RegistrationAsync(IsolatedSqlServerDatabase database, string email, int eventId)
	{
		await using var db = database.CreateContext();
		var userId = await db.Users.Where(user => user.Email == email).Select(user => user.Id).SingleAsync();
		var registration = new Registration
		{
			UserId = userId, EventId = eventId, CreatedAt = new DateTime(2026, 4, 10, 9, 0, 0)
		};
		db.Registrations.Add(registration);
		await db.SaveChangesAsync();
		return registration.Id;
	}

	private static async Task<int> RegistrationCountAsync(IsolatedSqlServerDatabase database, int eventId)
	{
		await using var db = database.CreateContext();
		return await db.Registrations.CountAsync(registration => registration.EventId == eventId);
	}

	// ---------------------------------------------------------------------------------------------
	// Controlled cross-workflow interleavings (manual SQL Server lock gate).
	// ---------------------------------------------------------------------------------------------

	/// <summary>
	/// Holds the Event-row lock with the same UPDLOCK/HOLDLOCK convention as the application, on its
	/// own connection and transaction. The competing writer is simulated by SQL issued inside this
	/// transaction; a no-op commit models "the request under test obtains the lock first".
	/// </summary>
	private sealed class EventLockHolder : IAsyncDisposable
	{
		private readonly IsolatedSqlServerDatabase _database;
		private readonly SqlConnection _connection;
		private readonly SqlTransaction _transaction;
		private readonly int _eventId;
		private bool _completed;

		private EventLockHolder(IsolatedSqlServerDatabase database, SqlConnection connection,
			SqlTransaction transaction, int eventId, short sessionId)
		{
			_database = database;
			_connection = connection;
			_transaction = transaction;
			_eventId = eventId;
			SessionId = sessionId;
		}

		public short SessionId { get; }

		public static async Task<EventLockHolder> AcquireAsync(IsolatedSqlServerDatabase database, int eventId)
		{
			var connection = new SqlConnection(database.ConnectionString);
			await connection.OpenAsync();
			var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted);
			await using (var spid = new SqlCommand("SELECT CAST(@@SPID AS smallint)", connection, transaction))
			{
				var sessionId = (short)(await spid.ExecuteScalarAsync())!;
				await using var lockCommand = new SqlCommand(
					"SELECT [Id] FROM [Events] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = @id", connection, transaction);
				lockCommand.Parameters.AddWithValue("@id", eventId);
				Assert.NotNull(await lockCommand.ExecuteScalarAsync());
				return new EventLockHolder(database, connection, transaction, eventId, sessionId);
			}
		}

		/// <summary>Observes (via SQL Server DMVs, not elapsed time) that a request is blocked behind this holder.</summary>
		public async Task WaitUntilBlockingAsync()
		{
			var deadline = DateTime.UtcNow.AddSeconds(15);
			await using var observer = new SqlConnection(_database.ConnectionString);
			await observer.OpenAsync();
			while (DateTime.UtcNow < deadline)
			{
				await using var probe = new SqlCommand(
					"SELECT COUNT(*) FROM sys.dm_exec_requests WHERE blocking_session_id = @spid AND wait_type LIKE 'LCK_M_%'",
					observer);
				probe.Parameters.AddWithValue("@spid", SessionId);
				if ((int)(await probe.ExecuteScalarAsync())! > 0)
				{
					return;
				}
				await Task.Delay(25);
			}
			Assert.Fail("INCONCLUSIVE: no request was observed waiting on the held Event-row lock.");
		}

		public async Task MoveStartIntoPastAsync()
		{
			await ExecuteAsync("UPDATE [Events] SET [StartDateTime] = '2026-04-15T11:00:00', " +
				"[EndDateTime] = '2026-04-15T13:00:00' WHERE [Id] = @id");
		}

		public async Task SetStatusAsync(EventStatus status)
		{
			await ExecuteAsync($"UPDATE [Events] SET [Status] = {(int)status} WHERE [Id] = @id");
		}

		private async Task ExecuteAsync(string sql)
		{
			await using var command = new SqlCommand(sql, _connection, _transaction);
			command.Parameters.AddWithValue("@id", _eventId);
			Assert.Equal(1, await command.ExecuteNonQueryAsync());
		}

		public async Task CommitAsync()
		{
			await _transaction.CommitAsync();
			_completed = true;
		}

		public async ValueTask DisposeAsync()
		{
			if (!_completed)
			{
				await _transaction.RollbackAsync();
			}
			await _transaction.DisposeAsync();
			await _connection.DisposeAsync();
		}
	}

	/// <summary>
	/// Schedule: (1) holder locks the Event row; (2) the request under test starts and is observed blocked
	/// on that lock; (3) the holder commits either a competing change (competitor first) or nothing
	/// (request first); (4) the request completes against the committed state.
	/// </summary>
	private static async Task<HttpResponseMessage> RunBehindEventLockAsync(IsolatedSqlServerDatabase database,
		int eventId, Func<Task<HttpResponseMessage>> request, Func<EventLockHolder, Task>? competitor)
	{
		await using var holder = await EventLockHolder.AcquireAsync(database, eventId);
		var pending = request();
		await holder.WaitUntilBlockingAsync();
		Assert.False(pending.IsCompleted);
		if (competitor is not null)
		{
			await competitor(holder);
		}
		await holder.CommitAsync();
		return await pending.WaitAsync(TimeSpan.FromSeconds(30));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Interleaving_EditStartVersusPublish_DecidesOnCommittedState(bool editFirst)
	{
		await using var database = await IsolatedSqlServerDatabase.CreateAsync();
		using var host = CreateHost(database, FixedClock());
		var (ownerId, _) = await AccountsAsync(host);
		var categoryId = await CategoryAsync(database);
		var id = await EventAsync(database, categoryId, ownerId, "Interleaved Publish", EventStatus.Draft);
		using var owner = Browser(host);
		await SignInAsync(owner, OwnerEmail);
		var token = await FormTokenAsync(owner, "/Events/Manage");
		var fields = new Dictionary<string, string> { ["__RequestVerificationToken"] = token };

		var response = await RunBehindEventLockAsync(database, id,
			() => SendFormAsync(owner, $"/Events/Publish/{id}", fields),
			editFirst ? holder => holder.MoveStartIntoPastAsync() : null);

		Assert.Equal("/Events/Manage", Location(response).AbsolutePath);
		var saved = await ReadEventAsync(database, id);
		if (editFirst)
		{
			Assert.Equal(EventStatus.Draft, saved.Status);
			Assert.Equal(new DateTime(2026, 4, 15, 11, 0, 0), saved.StartDateTime);
			await AssertFeedbackAsync(await owner.GetAsync("/Events/Manage"), "error-message", "alert",
				"A Draft Event can be published only before its start date and time.");
		}
		else
		{
			Assert.Equal(EventStatus.Published, saved.Status);
			// A later Edit sees the committed Published status and applies its Published-Event rules.
			var editToken = await FormTokenAsync(owner, $"/Events/Edit/{id}");
			var edit = await SendFormAsync(owner, $"/Events/Edit/{id}", ValidFields(categoryId, editToken));
			Assert.Equal("/Events/Manage", Location(edit).AbsolutePath);
			var edited = await ReadEventAsync(database, id);
			Assert.Equal(EventStatus.Published, edited.Status);
			Assert.Equal("Robotics Workshop", edited.Title);
			Assert.Equal(ownerId, edited.OrganizerId);
		}
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Interleaving_EditStartVersusOrganizerCancel_DecidesOnCommittedState(bool editFirst)
	{
		await using var database = await IsolatedSqlServerDatabase.CreateAsync();
		using var host = CreateHost(database, FixedClock());
		var (ownerId, _) = await AccountsAsync(host);
		var categoryId = await CategoryAsync(database);
		var id = await EventAsync(database, categoryId, ownerId, "Interleaved Cancel", EventStatus.Published);
		using var owner = Browser(host);
		await SignInAsync(owner, OwnerEmail);
		var token = await FormTokenAsync(owner, "/Events/Manage");
		var fields = new Dictionary<string, string> { ["__RequestVerificationToken"] = token };

		var response = await RunBehindEventLockAsync(database, id,
			() => SendFormAsync(owner, $"/Events/Cancel/{id}", fields),
			editFirst ? holder => holder.MoveStartIntoPastAsync() : null);

		Assert.Equal("/Events/Manage", Location(response).AbsolutePath);
		var saved = await ReadEventAsync(database, id);
		Assert.Equal(ownerId, saved.OrganizerId);
		if (editFirst)
		{
			Assert.Equal(EventStatus.Published, saved.Status);
			await AssertFeedbackAsync(await owner.GetAsync("/Events/Manage"), "error-message", "alert",
				"A Published Event can be cancelled only before it starts.");
		}
		else
		{
			Assert.Equal(EventStatus.Cancelled, saved.Status);
			// A later Edit sees Cancelled and is refused without changing any field.
			var before = EventFields(saved);
			var edit = await SendFormAsync(owner, $"/Events/Edit/{id}", ValidFields(categoryId, token));
			Assert.Equal("/Events/Manage", Location(edit).AbsolutePath);
			Assert.Equal(before, EventFields(await ReadEventAsync(database, id)));
		}
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Interleaving_EditStartVersusAdminCancel_DecidesOnCommittedStateAndKeepsPageState(bool editFirst)
	{
		await using var database = await IsolatedSqlServerDatabase.CreateAsync();
		using var host = CreateHost(database, FixedClock());
		var (_, otherId) = await AccountsAsync(host);
		await GrantAdministratorAsync(host, ParticipantEmail);
		var categoryId = await CategoryAsync(database);
		var id = await EventAsync(database, categoryId, otherId, "Interleaved Admin Cancel", EventStatus.Published);

		// The Administrator route stays Administrator-only: an Organizer-only POST is denied, no change.
		using var organizer = Browser(host);
		await SignInAsync(organizer, OwnerEmail);
		var organizerToken = await FormTokenAsync(organizer, "/Events/Manage");
		var denied = await SendFormAsync(organizer, $"/Admin/CancelEvent/{id}",
			new Dictionary<string, string> { ["__RequestVerificationToken"] = organizerToken });
		Assert.Equal("/Account/AccessDenied", Location(denied).AbsolutePath);
		Assert.Equal(EventStatus.Published, (await ReadEventAsync(database, id)).Status);

		using var admin = Browser(host);
		await SignInAsync(admin, ParticipantEmail);
		var token = await FormTokenAsync(admin, "/Admin/Events?page=2&pageSize=25");
		var fields = new Dictionary<string, string> { ["__RequestVerificationToken"] = token };

		var response = await RunBehindEventLockAsync(database, id,
			() => SendFormAsync(admin, $"/Admin/CancelEvent/{id}?page=2&pageSize=25", fields),
			editFirst ? holder => holder.MoveStartIntoPastAsync() : null);

		var destination = Location(response);
		Assert.Equal("/Admin/Events", destination.AbsolutePath);
		var query = QueryHelpers.ParseQuery(destination.Query);
		Assert.Equal("2", query["page"].ToString());
		Assert.Equal("25", query["pageSize"].ToString());
		var saved = await ReadEventAsync(database, id);
		Assert.Equal(otherId, saved.OrganizerId);
		var feedback = await (await admin.GetAsync(destination.PathAndQuery)).Content.ReadAsStringAsync();
		if (editFirst)
		{
			Assert.Equal(EventStatus.Published, saved.Status);
			Assert.Contains("A Published Event can be cancelled only before it starts.", feedback);
		}
		else
		{
			Assert.Equal(EventStatus.Cancelled, saved.Status);
			Assert.Contains("Interleaved Admin Cancel was cancelled by an Administrator.", feedback);
		}
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Interleaving_EditStartVersusRegistrationCancel_ChecksLockedStartAndOwnedRow(bool editFirst)
	{
		await using var database = await IsolatedSqlServerDatabase.CreateAsync();
		using var host = CreateHost(database, FixedClock());
		var (ownerId, _) = await AccountsAsync(host);
		var categoryId = await CategoryAsync(database);
		var id = await EventAsync(database, categoryId, ownerId, "Interleaved Withdrawal", EventStatus.Published);
		await using (var db = database.CreateContext())
		{
			var item = await db.Events.SingleAsync(e => e.Id == id);
			item.Capacity = 2;
			await db.SaveChangesAsync();
		}
		var participantRegistration = await RegistrationAsync(database, ParticipantEmail, id);
		var otherRegistration = await RegistrationAsync(database, OtherEmail, id);

		using var participant = Browser(host);
		await SignInAsync(participant, ParticipantEmail);
		var token = await FormTokenAsync(participant, "/Registrations/Mine");
		var fields = new Dictionary<string, string> { ["__RequestVerificationToken"] = token };

		// A foreign Registration ID is refused before any lock is taken and leaves the row present.
		var foreign = await SendFormAsync(participant, $"/Registrations/Cancel/{otherRegistration}", fields);
		Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);

		var response = await RunBehindEventLockAsync(database, id,
			() => SendFormAsync(participant, $"/Registrations/Cancel/{participantRegistration}", fields),
			editFirst ? holder => holder.MoveStartIntoPastAsync() : null);

		Assert.Equal("/Registrations/Mine", Location(response).AbsolutePath);
		await using var verify = database.CreateContext();
		Assert.True(await verify.Registrations.AnyAsync(r => r.Id == otherRegistration));
		if (editFirst)
		{
			Assert.True(await verify.Registrations.AnyAsync(r => r.Id == participantRegistration));
			await AssertFeedbackAsync(await participant.GetAsync("/Registrations/Mine"), "error-message", "alert",
				"A Registration can be cancelled only before the Event begins.");
		}
		else
		{
			Assert.False(await verify.Registrations.AnyAsync(r => r.Id == participantRegistration));
			// A subsequent capacity Edit observes the reduced current count (1), so Capacity 1 is accepted.
			using var owner = Browser(host);
			await SignInAsync(owner, OwnerEmail);
			var editToken = await FormTokenAsync(owner, $"/Events/Edit/{id}");
			var editFields = ValidFields(categoryId, editToken);
			editFields["Capacity"] = "1";
			var edit = await SendFormAsync(owner, $"/Events/Edit/{id}", editFields);
			Assert.Equal("/Events/Manage", Location(edit).AbsolutePath);
			Assert.Equal(1, (await ReadEventAsync(database, id)).Capacity);
			Assert.Equal(1, await RegistrationCountAsync(database, id));
		}
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Interleaving_RegisterVersusEventCancellation_NeverRegistersForCancelledEvent(bool cancellationFirst)
	{
		await using var database = await IsolatedSqlServerDatabase.CreateAsync();
		using var host = CreateHost(database, FixedClock());
		var (ownerId, _) = await AccountsAsync(host);
		var categoryId = await CategoryAsync(database);
		var id = await EventAsync(database, categoryId, ownerId, "Interleaved Register", EventStatus.Published);
		await using (var db = database.CreateContext())
		{
			var item = await db.Events.SingleAsync(e => e.Id == id);
			item.Capacity = 1;
			await db.SaveChangesAsync();
		}

		using var participant = Browser(host);
		await SignInAsync(participant, ParticipantEmail);
		var token = await FormTokenAsync(participant, $"/Events/Details/{id}");
		var fields = new Dictionary<string, string> { ["__RequestVerificationToken"] = token };

		var response = await RunBehindEventLockAsync(database, id,
			() => SendFormAsync(participant, $"/Registrations/Register/{id}", fields),
			cancellationFirst ? holder => holder.SetStatusAsync(EventStatus.Cancelled) : null);

		if (cancellationFirst)
		{
			Assert.Equal("/Events", Location(response).AbsolutePath);
			Assert.Equal(0, await RegistrationCountAsync(database, id));
			Assert.Equal(EventStatus.Cancelled, (await ReadEventAsync(database, id)).Status);
		}
		else
		{
			Assert.Equal($"/Events/Details/{id}", Location(response).AbsolutePath);
			Assert.Equal(1, await RegistrationCountAsync(database, id));

			// The owner's later cancellation succeeds; a further Register is refused and count stays 1.
			using var owner = Browser(host);
			await SignInAsync(owner, OwnerEmail);
			var ownerToken = await FormTokenAsync(owner, "/Events/Manage");
			var cancel = await SendFormAsync(owner, $"/Events/Cancel/{id}",
				new Dictionary<string, string> { ["__RequestVerificationToken"] = ownerToken });
			Assert.Equal("/Events/Manage", Location(cancel).AbsolutePath);
			Assert.Equal(EventStatus.Cancelled, (await ReadEventAsync(database, id)).Status);

			using var late = Browser(host);
			await SignInAsync(late, OtherEmail);
			var lateToken = await FormTokenAsync(late, $"/Events/Details/{id}");
			var refused = await SendFormAsync(late, $"/Registrations/Register/{id}",
				new Dictionary<string, string> { ["__RequestVerificationToken"] = lateToken });
			Assert.Equal("/Events", Location(refused).AbsolutePath);
		}

		var final = await ReadEventAsync(database, id);
		Assert.True(await RegistrationCountAsync(database, id) <= final.Capacity);
	}

	// ---------------------------------------------------------------------------------------------
	// Application-time policy: eligibility follows the injected clock's zone, not the host's zone.
	// ---------------------------------------------------------------------------------------------

	[Theory]
	[InlineData(59, true)]
	[InlineData(60, false)]
	public async Task Eligibility_UsesInjectedClockZoneAtExactStart(int minutesAfterMidnightUtc, bool expectedAllowed)
	{
		// Event starts 2026-05-01 10:00 application-local. The clock's zone is UTC+09:00, deliberately
		// unlike the host machine's zone: 00:59Z is 09:59 local (open), 01:00Z is exactly 10:00 (closed).
		var clock = new FakeTimeProvider(new DateTimeOffset(2026, 5, 1, 0, 0, 0, TimeSpan.Zero)
			.AddMinutes(minutesAfterMidnightUtc));
		clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("CemsFixedUtcPlus9", TimeSpan.FromHours(9),
			"CEMS fixed UTC+09 test zone", "CEMS fixed UTC+09 test zone"));
		await using var database = await IsolatedSqlServerDatabase.CreateAsync();
		using var host = CreateHost(database, clock);
		var (ownerId, _) = await AccountsAsync(host);
		var categoryId = await CategoryAsync(database);
		var id = await EventAsync(database, categoryId, ownerId, "Zone Boundary", EventStatus.Published);

		using var participant = Browser(host);
		await SignInAsync(participant, ParticipantEmail);
		var token = await FormTokenAsync(participant, "/Registrations/Mine");
		var response = await SendFormAsync(participant, $"/Registrations/Register/{id}",
			new Dictionary<string, string> { ["__RequestVerificationToken"] = token });

		Assert.Equal(expectedAllowed ? $"/Events/Details/{id}" : "/Events", Location(response).AbsolutePath);
		Assert.Equal(expectedAllowed ? 1 : 0, await RegistrationCountAsync(database, id));
	}

	// ---------------------------------------------------------------------------------------------
	// Account-form abuse prevention.
	// ---------------------------------------------------------------------------------------------

	[Fact]
	public async Task AccountPosts_RateLimit_AllowsRefusesAndIsolatesPartitions()
	{
		await using var database = await IsolatedSqlServerDatabase.CreateAsync();
		using var host = CreateHost(database, FixedClock(), Budget(2, 60));
		await AccountsAsync(host);

		// Initial request: the normal Identity sign-in result.
		using var client = PartitionBrowser(host, PartitionA);
		var allowed = await LoginPostAsync(client, ParticipantEmail, Password);
		Assert.Equal("/Events", Location(allowed).AbsolutePath);
		var failed = await LoginPostAsync(client, ParticipantEmail, "WrongPassword9");
		Assert.Equal(HttpStatusCode.OK, failed.StatusCode);
		Assert.Contains("Invalid login attempt.", await failed.Content.ReadAsStringAsync());

		// Budget exhausted: HTTP 429, retry guidance and Retry-After metadata (valid token, so not a 400).
		var refused = await LoginPostAsync(client, ParticipantEmail, Password);
		Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
		Assert.Equal("Too many attempts. Please try again later.", await refused.Content.ReadAsStringAsync());
		Assert.True(refused.Headers.TryGetValues("Retry-After", out var retryAfter));
		Assert.True(int.Parse(retryAfter!.Single()) >= 1);

		// Account creation has its own budget; once exhausted, a rejected create writes no user row.
		using var registrar = PartitionBrowser(host, PartitionA);
		Assert.Equal("/Events", Location(await RegisterAccountPostAsync(registrar, "limit1@example.test")).AbsolutePath);
		Assert.Equal("/Events", Location(await RegisterAccountPostAsync(registrar, "limit2@example.test")).AbsolutePath);
		var rejectedCreate = await RegisterAccountPostAsync(registrar, "limit3@example.test");
		Assert.Equal(HttpStatusCode.TooManyRequests, rejectedCreate.StatusCode);
		await using (var db = database.CreateContext())
		{
			Assert.False(await db.Users.AnyAsync(user => user.Email == "limit3@example.test"));
			Assert.True(await db.Users.AnyAsync(user => user.Email == "limit2@example.test"));
		}

		// A different client address has its own budget and signs in normally.
		using var other = PartitionBrowser(host, PartitionB);
		Assert.Equal("/Events", Location(await LoginPostAsync(other, ParticipantEmail, Password)).AbsolutePath);
	}

	[Fact]
	public async Task AccountPosts_RateLimit_ReplenishesAfterWindow()
	{
		await using var database = await IsolatedSqlServerDatabase.CreateAsync();
		using var host = CreateHost(database, FixedClock(), Budget(1, 1));
		await AccountsAsync(host);
		using var client = PartitionBrowser(host, PartitionA);

		Assert.Equal(HttpStatusCode.OK, (await LoginPostAsync(client, ParticipantEmail, "WrongPassword9")).StatusCode);
		var refused = await LoginPostAsync(client, ParticipantEmail, "WrongPassword9");
		Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
		var retrySeconds = int.Parse(refused.Headers.GetValues("Retry-After").Single());

		// A deliberately short test window: wait the advertised Retry-After plus a margin, then recover.
		await Task.Delay(TimeSpan.FromSeconds(retrySeconds) + TimeSpan.FromMilliseconds(500));
		var recovered = await LoginPostAsync(client, ParticipantEmail, Password);
		Assert.Equal("/Events", Location(recovered).AbsolutePath);
	}

	[Fact]
	public async Task RateLimitPolicy_AppliesOnlyToAccountFormPosts()
	{
		await using var database = await IsolatedSqlServerDatabase.CreateAsync();
		using var host = CreateHost(database, FixedClock(), Budget(1, 60));
		var (ownerId, _) = await AccountsAsync(host);
		var categoryId = await CategoryAsync(database);
		var id = await EventAsync(database, categoryId, ownerId, "Unthrottled Registration", EventStatus.Published);

		using var participant = Browser(host); // Uses the single Login permit for the "unknown" partition.
		await SignInAsync(participant, ParticipantEmail);

		var actions = host.Services.GetRequiredService<EndpointDataSource>().Endpoints
			.Select(endpoint => (endpoint, action: endpoint.Metadata.GetMetadata<ControllerActionDescriptor>()))
			.Where(item => item.action is not null)
			.ToList();
		string? Policy(string controller, string action, string method) => actions
			.Where(item => item.action!.ControllerName == controller && item.action.ActionName == action &&
				(item.endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.Contains(method) ?? false))
			.Select(item => item.endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName)
			.Single();
		Assert.Equal(AccountRateLimitOptions.PolicyName, Policy("Account", "Login", "POST"));
		Assert.Equal(AccountRateLimitOptions.PolicyName, Policy("Account", "Register", "POST"));
		Assert.Null(Policy("Account", "Login", "GET"));
		Assert.Null(Policy("Account", "Register", "GET"));
		Assert.Null(Policy("Registrations", "Register", "POST"));

		// Behaviourally, Event registration is not limited by the exhausted account budget.
		var token = await FormTokenAsync(participant, $"/Events/Details/{id}");
		for (var attempt = 0; attempt < 3; attempt++)
		{
			var response = await SendFormAsync(participant, $"/Registrations/Register/{id}",
				new Dictionary<string, string> { ["__RequestVerificationToken"] = token });
			Assert.Equal($"/Events/Details/{id}", Location(response).AbsolutePath);
		}
		Assert.Equal(1, await RegistrationCountAsync(database, id)); // Later attempts were duplicates.
	}

	[Fact]
	public async Task InvalidLogins_UseGenericFeedback_AndInheritedPolicyDoesNotLockAccounts()
	{
		await using var database = await IsolatedSqlServerDatabase.CreateAsync();
		using var host = CreateHost(database, FixedClock());
		await AccountsAsync(host);
		using var client = Browser(host);

		for (var attempt = 0; attempt < 6; attempt++)
		{
			var wrong = await LoginPostAsync(client, ParticipantEmail, "WrongPassword9");
			Assert.Contains("Invalid login attempt.", await wrong.Content.ReadAsStringAsync());
		}
		var unknown = await LoginPostAsync(client, "nobody@example.test", "WrongPassword9");
		Assert.Contains("Invalid login attempt.", await unknown.Content.ReadAsStringAsync());

		// lockoutOnFailure: false (recorded decision) — failures do not count toward an account lockout.
		await using (var db = database.CreateContext())
		{
			var user = await db.Users.AsNoTracking().SingleAsync(u => u.Email == ParticipantEmail);
			Assert.Equal(0, user.AccessFailedCount);
			Assert.Null(user.LockoutEnd);
		}
		Assert.Equal("/Events", Location(await LoginPostAsync(client, ParticipantEmail, Password)).AbsolutePath);
	}

	// ---------------------------------------------------------------------------------------------
	// Unexpected-error boundary, HTTP diagnostics and security events.
	// ---------------------------------------------------------------------------------------------

	private static void AssertGenericErrorPage(string html)
	{
		Assert.Contains("<h1>Something went wrong</h1>", html);
		Assert.Contains("We could not complete your request. Please try again later.", html);
		Assert.Contains("href=\"/Events\"", html);
		Assert.Contains("Reference:", html);
		Assert.DoesNotContain("InvalidOperationException", html);
		Assert.DoesNotContain("Temporary Lesson 9", html);
		Assert.DoesNotContain("FictionalFaultSecret", html);
		Assert.DoesNotContain("fault-db", html);
		Assert.DoesNotContain("TestOnlyFaultController", html);
		Assert.DoesNotContain(" at CampusEvents", html);
	}

	[Fact]
	public async Task UnexpectedFault_NonDevelopment_ReturnsGenericError500_WhileExpectedRefusalsKeepTheirResponses()
	{
		await using var database = await IsolatedSqlServerDatabase.CreateAsync();
		using var host = CreateHost(database, FixedClock());
		await AccountsAsync(host);
		using var visitor = Browser(host);

		var getFault = await visitor.GetAsync("/__test-only/fault");
		Assert.Equal(HttpStatusCode.InternalServerError, getFault.StatusCode);
		AssertGenericErrorPage(await getFault.Content.ReadAsStringAsync());
		Assert.Contains("no-store", getFault.Headers.CacheControl?.ToString() ?? string.Empty);

		var postFault = await visitor.PostAsync("/__test-only/fault", new FormUrlEncodedContent(new Dictionary<string, string>()));
		Assert.Equal(HttpStatusCode.InternalServerError, postFault.StatusCode);
		AssertGenericErrorPage(await postFault.Content.ReadAsStringAsync());

		var direct = await visitor.GetAsync("/Home/Error");
		Assert.Equal(HttpStatusCode.InternalServerError, direct.StatusCode);
		AssertGenericErrorPage(await direct.Content.ReadAsStringAsync());

		// Expected refusals are not converted into the generic 500 page.
		Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync("/Events/Details/999999")).StatusCode);
		Assert.Equal("/Account/Login", Location(await visitor.GetAsync("/Admin")).AbsolutePath);
		using var participant = Browser(host);
		await SignInAsync(participant, ParticipantEmail);
		Assert.Equal("/Account/AccessDenied", Location(await participant.GetAsync("/Admin")).AbsolutePath);
		var accessDenied = await participant.GetAsync("/Account/AccessDenied");
		Assert.Equal(HttpStatusCode.Forbidden, accessDenied.StatusCode);
	}

	[Fact]
	public async Task HttpLogging_RecordsMetadataOnlyFor200_429And500()
	{
		var logs = new CapturingLoggerProvider();
		await using var database = await IsolatedSqlServerDatabase.CreateAsync();
		using var host = CreateHost(database, FixedClock(), Budget(1, 60), logs);
		await AccountsAsync(host);
		using var client = PartitionBrowser(host, PartitionA);

		const string querySecret = "QuerySecretValue7731";
		const string passwordSecret = "FictionalPassw0rd!Secret";
		Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/Events?search={querySecret}")).StatusCode);

		// Capture the actual anti-forgery token and cookie values so their absence can be asserted.
		var loginPage = await client.GetAsync("/Account/Login");
		var cookieValues = loginPage.Headers.TryGetValues("Set-Cookie", out var setCookies)
			? setCookies.Select(cookie => cookie.Split(';')[0].Split('=', 2)[1]).ToList() : new List<string>();
		var token = await FormTokenAsync(client, "/Account/Login");
		var form = new Dictionary<string, string>
		{
			["Email"] = ParticipantEmail, ["Password"] = passwordSecret, ["__RequestVerificationToken"] = token
		};
		Assert.Equal(HttpStatusCode.OK, (await SendFormAsync(client, "/Account/Login", form)).StatusCode);
		Assert.Equal(HttpStatusCode.TooManyRequests, (await SendFormAsync(client, "/Account/Login", form)).StatusCode);
		Assert.Equal(HttpStatusCode.InternalServerError, (await client.GetAsync("/__test-only/fault")).StatusCode);

		var entries = logs.HttpLogs;
		Assert.NotEmpty(entries); // Logging was enabled and captured, so absence below is meaningful.

		CapturedLog Find(string method, string path, string status)
		{
			var matches = entries.Where(entry =>
				entry.State.GetValueOrDefault("Method") == method &&
				entry.State.GetValueOrDefault("Path") == path &&
				entry.State.GetValueOrDefault("StatusCode") == status).ToList();
			Assert.True(matches.Count == 1, $"Expected one {method} {path} {status} entry; captured:\n" +
				string.Join("\n", entries.Select(entry => string.Join(", ", entry.State.Select(p => $"{p.Key}={p.Value}")))));
			return matches[0];
		}
		var get = Find("GET", "/Events", "200");
		Find("POST", "/Account/Login", "429");
		Find("GET", "/__test-only/fault", "500");
		Assert.True(get.State.ContainsKey("Duration"));

		var allowedKeys = new[] { "Method", "PathBase", "Path", "StatusCode", "Duration", "{OriginalFormat}" };
		var forbidden = new List<string>
		{
			querySecret, "search=", passwordSecret, token, ParticipantEmail,
			"FictionalFaultSecret", "fault-db", "Cookie", ".AspNetCore."
		};
		forbidden.AddRange(cookieValues.Where(value => value.Length > 8));
		foreach (var entry in entries)
		{
			Assert.All(entry.State.Keys, key => Assert.Contains(key, allowedKeys));
			var text = entry.Message + " " + string.Join(" ", entry.State.Values);
			Assert.All(forbidden, value => Assert.DoesNotContain(value, text));
		}
	}

	[Fact]
	public async Task SecurityEvents_RecordBoundedServerResolvedMetadata_WithoutRosterOrSecrets()
	{
		var logs = new CapturingLoggerProvider();
		await using var database = await IsolatedSqlServerDatabase.CreateAsync();
		using var host = CreateHost(database, FixedClock(), logs: logs);
		var (ownerId, otherId) = await AccountsAsync(host);
		await GrantAdministratorAsync(host, OtherEmail); // other = Organizer + Administrator (dual role)
		var participantId = await UserIdAsync(database, ParticipantEmail);
		var categoryId = await CategoryAsync(database);
		var ownedByOwner = await EventAsync(database, categoryId, ownerId, "Owner Roster", EventStatus.Published);
		var ownedByOther = await EventAsync(database, categoryId, otherId, "Other Roster", EventStatus.Published);
		var draft = await EventAsync(database, categoryId, ownerId, "Owner Draft", EventStatus.Draft);
		await RegistrationAsync(database, ParticipantEmail, ownedByOwner);
		await RegistrationAsync(database, ParticipantEmail, ownedByOther);

		// (a) Ordinary Organizer requests a foreign roster: 404, no roster, one bounded denial event.
		using var owner = Browser(host);
		await SignInAsync(owner, OwnerEmail);
		var refused = await owner.GetAsync($"/Events/Registrations/{ownedByOther}");
		Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
		Assert.DoesNotContain(ParticipantEmail, await refused.Content.ReadAsStringAsync());
		Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync($"/Events/Registrations/{ownedByOwner}")).StatusCode);

		// (b) Dual-role foreign read is the only path to a foreign roster and is recorded.
		using var dual = Browser(host);
		await SignInAsync(dual, OtherEmail);
		Assert.Equal(HttpStatusCode.OK, (await dual.GetAsync($"/Events/Registrations/{ownedByOwner}")).StatusCode);

		// (c) Administrator grants Organizer; a forged actor field in the body is ignored.
		var token = await FormTokenAsync(dual, "/AdminUsers");
		var grantFields = new Dictionary<string, string> { ["__RequestVerificationToken"] = token, ["ActorId"] = ownerId };
		Assert.Equal("/AdminUsers", Location(await SendFormAsync(dual, $"/AdminUsers/GrantOrganizer/{participantId}", grantFields)).AbsolutePath);
		Assert.Equal("/AdminUsers", Location(await SendFormAsync(dual, $"/AdminUsers/GrantOrganizer/{participantId}", grantFields)).AbsolutePath);

		// (d) Refused and successful Administrator cancellations are logged with different outcomes.
		var cancelFields = new Dictionary<string, string> { ["__RequestVerificationToken"] = token };
		await SendFormAsync(dual, $"/Admin/CancelEvent/{draft}", cancelFields);
		await SendFormAsync(dual, $"/Admin/CancelEvent/{ownedByOwner}", cancelFields);
		Assert.Equal(EventStatus.Draft, (await ReadEventAsync(database, draft)).Status);
		Assert.Equal(EventStatus.Cancelled, (await ReadEventAsync(database, ownedByOwner)).Status);

		// (e) A controlled unexpected fault: generic browser response, not a security event.
		var fault = await dual.GetAsync("/__test-only/fault");
		Assert.Equal(HttpStatusCode.InternalServerError, fault.StatusCode);
		AssertGenericErrorPage(await fault.Content.ReadAsStringAsync());

		var events = logs.SecurityEvents;
		void AssertEvent(string action, string actor, string targetType, string target, string outcome, int count = 1) =>
			Assert.Equal(count, events.Count(entry =>
				entry.State["Action"] == action && entry.State["ActorId"] == actor &&
				entry.State["TargetType"] == targetType && entry.State["TargetId"] == target &&
				entry.State["Outcome"] == outcome));
		AssertEvent("RosterRead", ownerId, "Event", ownedByOther.ToString(), "DeniedOrMissing");
		AssertEvent("ForeignRosterRead", otherId, "Event", ownedByOwner.ToString(), "Succeeded");
		AssertEvent("OrganizerGrant", otherId, "User", participantId, "Succeeded");
		AssertEvent("AdminEventCancel", otherId, "Event", draft.ToString(), "RefusedIneligibleStatus");
		AssertEvent("AdminEventCancel", otherId, "Event", draft.ToString(), "Succeeded", count: 0);
		AssertEvent("AdminEventCancel", otherId, "Event", ownedByOwner.ToString(), "Succeeded");
		Assert.DoesNotContain(events, entry => entry.State["ActorId"] == ownerId && entry.State["Action"] == "OrganizerGrant");
		Assert.DoesNotContain(events, entry => entry.State["Action"] == "ForeignRosterRead" && entry.State["ActorId"] == ownerId);

		var forbidden = new[] { ParticipantEmail, OwnerEmail, OtherEmail, Password, "FictionalFaultSecret", "fault-db" };
		foreach (var entry in events)
		{
			Assert.False(string.IsNullOrWhiteSpace(entry.State["TraceId"]));
			var text = entry.Message + " " + string.Join(" ", entry.State.Values);
			Assert.All(forbidden, value => Assert.DoesNotContain(value, text));
		}
	}
}
