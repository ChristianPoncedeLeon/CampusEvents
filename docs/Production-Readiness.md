# CEMS — Production-Readiness Register (Lessons 9–10)

This register records operating decisions and evidence that the SRS does not number. It sits **next to**, not inside, the SRS acceptance record in [RTM.md](../RTM.md). No new SRS identifiers are invented here.

- **Control status values:** `VERIFIED`, `NOT VERIFIED`, `INCONCLUSIVE`, `NOT APPLICABLE`, `BLOCKED—HOST NOT SPECIFIED`, `BLOCKED—POLICY UNDECIDED`.
- **Evidence context:** 2026-12-10, Windows 11 developer workstation, .NET SDK 10.0.402, `net10.0`, SQL Server 2025 Express (17.0.1165.4) at `.\SQLEXPRESS`.
- **Automated suite:** per-test GUID databases on that instance via `CEMS_TEST_SQLSERVER`.
- **Manual checks:** disposable databases `CemsL9Err` / `CemsL9Perf` (dropped afterwards). The Development database `CampusEventsDb` was only read, for the backup rehearsal.
- **Owners:** named by role. For the course, the student holds the application roles. The instructor/institution holds the policy roles until Lesson 10 names a host.

## Control register

| Control ID | Owner | Environment and artifact | Check / observation | Status | Decision or next action |
| --- | --- | --- | --- | --- | --- |
| OPS-ACCOUNT | Application maintainer | `Program.cs` limiter `account-post`; `AccountController` Login/Register POST; HTTP tests | Allowed → 429 (+`Retry-After`, no user row on rejected create) → recovery (window or other partition) observed in tests and with curl against the Release build | VERIFIED (local) | Lab budget 5/60 s per path+address. A production budget needs traffic data (campus NAT): BLOCKED—POLICY UNDECIDED. Lockout stays off (see below) |
| OPS-HTTP-LOG | Application maintainer / host operator | `AddHttpLogging` allowlist (method, path, status, duration); test sink; console sink in local Production run | Entries for 200/429/500 captured. Query, password, token, cookie, email and fault secret absent | VERIFIED (local) / BLOCKED—HOST NOT SPECIFIED (host sink) | Host chooses sink, access and retention in Lesson 10 |
| OPS-PRIV | Deployment operator / DBA / security owner | Runtime vs migration vs DBA matrix; `EXECUTE AS` probe on disposable DB | Data reads/writes and locking reads allowed. CREATE/ALTER/INDEX and role escalation refused | VERIFIED (probe) / BLOCKED—HOST NOT SPECIFIED | Host must create the two principals. Full-app run under a narrow login is pending (Lesson 10) |
| OPS-SECRETS | Host security owner | Secrets inventory; Data Protection key ring; cookie, TLS and proxy policy | Tracked files contain no credentials. Local key ring persisted across a restart (cookie still valid) | PARTIAL: local VERIFIED, host BLOCKED—HOST NOT SPECIFIED | Persistent and protected key ring plus HTTPS/HSTS checks on the real host |
| OPS-DATA | Data/privacy owner | Data inventory; security-event schema; negative-disclosure tests | Security events carry IDs only; rosters, emails and secrets absent; generic 500 page | VERIFIED (local) / BLOCKED—POLICY UNDECIDED (retention) | Retention and access periods for Registrations, logs and backups |
| OPS-SUPPLY | Release maintainer | NuGet audit; package update; artifact digest | GHSA-47j5-f64q-w7xc (moderate) resolved by 10.0.16; audit clean; local tar SHA-256 recorded; CI run 48640031427 passed 109/109 and its ZIP digest was re-verified after download | VERIFIED | Failure gate demonstrated by run 48649994593: a failing test skipped publish and produced no release artifact |
| OPS-RECOVERY | DBA / operations / security owner | COPY_ONLY backup → separate restore → read-backs; SOP; runbook; playbook tabletop | Restore matched source counts and migration head; integrity checks 0; CHECKDB clean; copies removed | VERIFIED (rehearsal) / BLOCKED—POLICY UNDECIDED (RPO/RTO, contacts) | Institution sets RPO/RTO and incident contacts |
| OPS-TIME | Policy owner (student, for the course) | `TimeProvider.GetLocalNow()`; App Service `WEBSITE_TIME_ZONE` | Eligibility follows the injected clock's zone (UTC+09 test, exact start). **Decided 2026-12-10:** `SA Western Standard Time` (Atlantic Standard Time, UTC−04, no DST) | NOT VERIFIED (decision made; host check pending) | Set `WEBSITE_TIME_ZONE` on the Web App; verify a displayed Event time and the exact-start refusal on the live URL |
| OPS-BOOTSTRAP | Identity/security authority; deployment operator | `bootstrap-administrator` command (`Security/AdministratorBootstrap.cs`); `AdministratorBootstrapTests` | Fresh database → roles + Administrator, who can sign in and reach `/Admin/Events`. Re-run is idempotent and never changes a password. Missing/weak settings fail closed with nothing written. Logs hold the user id and outcome only | VERIFIED (tests) / NOT VERIFIED (host) | Run once against Azure SQL (SOP Step E) and record the outcome |

---

## Configuration inventory (names and owners, never values)

| Configuration or asset | Development source | Production owner or source | Required review |
| --- | --- | --- | --- |
| `ConnectionStrings:DefaultConnection` | User secrets (`UserSecretsId 3bdfa19d-…`) | Host secret store or managed identity; deployment operator | Correct server and database, `Encrypt=True`, runtime (least-privilege) principal only |
| Migration connection | Developer's own Windows identity (`dotnet ef`) | Deployment operator only. Kept **out of** the app's settings | Used only in SOP stage 3 |
| `SeedAccounts:*` | User secrets; applied only when `IsDevelopment()` | **None.** Never provisioned in production | `Program.cs` gates seeding by environment (verified by code review) |
| `ASPNETCORE_ENVIRONMENT` | Launch profile = Development | Host configuration = `Production` | Enables `UseExceptionHandler` and HSTS, disables seeding |
| `RateLimiting:AccountPost:*` | Defaults (5 / 60 s) | Application maintainer, via host configuration | Budget decision (OPS-ACCOUNT) |
| `Logging:LogLevel:Microsoft.AspNetCore.HttpLogging.HttpLoggingMiddleware` | `Information` in `appsettings.Development.json` | Host operator decides (off by default, because `Microsoft.AspNetCore` is `Warning`) | Sink, access, retention (OPS-HTTP-LOG) |
| Application time zone | Host local zone via `TimeProvider.System` | App Service setting `WEBSITE_TIME_ZONE = SA Western Standard Time` (policy owner) | OPS-TIME decided; verify on the host |
| `AdministratorBootstrap:Email` / `:Password` / `:DisplayName` | Not used | Operator's shell session only, for the one-time `bootstrap-administrator` run (SOP Step E); **never** in App Service settings or GitHub | Removed from the session right after the run |
| Azure OIDC identifiers (`AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`) and `AZURE_WEBAPP_NAME` | Not used | GitHub repository secrets/variable created with Deployment Center. Identifiers, not passwords; no client secret or publish profile exists | Federated credential limited to `main`; role scoped to the Web App |
| Identity application cookie | Identity defaults + `LoginPath` / `AccessDeniedPath` | Application owner | `HttpOnly` (default), `SameSite=Lax` (default), `Secure` behind HTTPS, 14-day sliding expiration (default; review), 30-min security-stamp validation |
| Data Protection key ring | `%LOCALAPPDATA%\ASP.NET\DataProtection-Keys` (user profile, persistent) | App Service (Windows) stores it automatically in `%HOME%\ASP.NET\DataProtection-Keys`: persistent shared storage that survives restarts and redeploys (F1 has a single instance) | Verify that a signed-in session survives a restart on the host |
| TLS, proxy, ports, SQL network | Kestrel on localhost | Infrastructure operator | HTTPS only externally; no forwarded headers configured, so add `UseForwardedHeaders` with **known proxies only** if the host terminates TLS upstream; SQL reachable only from the app |

**Secret review (2026-12-10).**
- `git ls-files` contains no `.env`, `secrets.json`, `.bak`/`.mdf`, publish output or roster export.
- `appsettings*.json` hold only logging levels and `AllowedHosts`.
- `git grep -i "password="` over tracked non-Markdown files finds only the fictional test value in `tests/CampusEvents.Tests/Lesson09TestSupport.cs` (`FictionalFaultSecret`).
- The connection string and seed passwords exist only in user secrets.

## Privilege matrix (five authorities)

| Authority | CEMS responsibility | Privileges that belong elsewhere |
| --- | --- | --- |
| Application runtime SQL principal | Run the EF Core/Identity queries and writes for normal requests: Users, Roles, Claims, Events, Categories, Registrations, including the `UPDLOCK, HOLDLOCK` locking reads | Server administration, schema migration, `db_owner`, `sa` |
| Migration/deployment SQL principal | Apply reviewed EF Core migrations during an authorized release (SOP stage 3) | Everyday web request processing; must not be in the app's configuration |
| SQL Server instance administrator / DBA | Manage the instance, provision the two principals, backups and restore | Use as the application's connection identity |
| Identity/security authority | Approve privileged-user provisioning (who becomes Administrator) and role governance | Being assumed equal to the CEMS Organizer/Administrator roles |
| Data/privacy owner | Approve roster access, retention, disclosure and incident decisions | Authority merely from knowing a database password |

The CEMS `Administrator` role governs **web operations only**. It is not `sysadmin`, and it can grant itself Organizer, which yields the UC-006 dual-role roster read. That is the documented limit of independent roles: CEMS **records** it (security events + playbook) but does not implement separation of duties, which would need its own approved requirement.

**Runtime-principal probe (2026-12-10, disposable `CemsL9Perf`, user `cems_runtime_probe` WITHOUT LOGIN in `db_datareader` + `db_datawriter`, via `EXECUTE AS USER`, all DML rolled back):**

| Operation | Result |
| --- | --- |
| SELECT Events ⋈ Registrations (2,000 rows) | allowed |
| INSERT Registration | allowed (1 row, rolled back) |
| UPDATE AspNetUsers | allowed (1 row, rolled back) |
| Locking read `WITH (UPDLOCK, HOLDLOCK)` (CEMS write protocol) | allowed |
| CREATE TABLE | refused (error 262) |
| CREATE INDEX on Events | refused (error 1088) |
| ALTER TABLE Events ADD column | refused (error 1088) |
| ALTER ROLE db_owner ADD MEMBER (self-escalation) | refused (error 15151) |
| DML on `__EFMigrationsHistory` | **allowed** — finding |

Interpretation: `db_datareader`/`db_datawriter` is enough for CEMS data paths, including the lock hints, and blocks schema changes. It also allows writes to `__EFMigrationsHistory`, so a production grant should be scoped to the application tables (schema- or object-level) rather than the fixed roles. The full application has not yet been exercised under a narrow login (PENDING — LESSON 10 host).

## Session keys, cookies, proxy and TLS policy

- **Key ring:** persistent storage readable only by the app's service identity, with encryption at rest (host mechanism) and backup kept alongside the database recovery plan. It must be shared when more than one instance serves CEMS. Rotating it invalidates all cookies, which is an incident tool.
- **Local restart observation (Release build, Production environment, 2026-12-10):**
  - A fictional account (`l9user@example.test`) signed in to the published artifact. The identity cookie was issued `HttpOnly`.
  - The process was stopped and the artifact restarted.
  - The old cookie jar still opened `/Registrations/Mine` (200), while an anonymous request was redirected to Login (302).
  - This works because the developer-profile key ring persists. A host whose key ring is ephemeral would sign everyone out, so verify on the host.
- **Cookies:** `HttpOnly`, `SameSite=Lax`, `Secure` in production (HTTPS-only site). Expiration/renewal stays at the Identity defaults pending an owner decision.
- **TLS/HSTS:** `UseHsts` and `UseHttpsRedirection` are active outside Development. Verify on the real host: HTTPS response, `Strict-Transport-Security`, no redirect loop. BLOCKED—HOST NOT SPECIFIED.
- **Proxy:** none configured. If the host terminates TLS upstream, add forwarded-header processing restricted to its known proxy addresses, before `UseHttpLogging` and the limiter. Never trust a client `X-Forwarded-For`.
- **Response headers (CSP, `X-Content-Type-Options`, `Referrer-Policy`, frame-ancestors):** not configured by CEMS. Decide with the host in Lesson 10 and test against Razor forms and static assets.
- **Host process identity:** run as a low-privilege service account with access only to the app folder, key ring and log sink. BLOCKED—HOST NOT SPECIFIED.

## OPS-ACCOUNT — abuse prevention and Identity policy

- **Policy.** Fixed window, `PermitLimit` 5, `Window` 60 s, `QueueLimit` 0, partitioned by `lower(path):remote-address`. It applies only to `AccountController.Login` POST and `AccountController.Register` POST (verified from endpoint metadata). Event registration (`RegistrationsController.Register`) is not limited.
- **Rejection.** HTTP 429, `Retry-After`, plain message "Too many attempts. Please try again later.". The database is unchanged; no user row is created on a rejected create.
- **Evidence.** Tests `AccountPosts_RateLimit_AllowsRefusesAndIsolatesPartitions`, `AccountPosts_RateLimit_ReplenishesAfterWindow`, `RateLimitPolicy_AppliesOnlyToAccountFormPosts`, plus a curl run against the Release build (Production mode, disposable DB, valid anti-forgery token on every POST, 2026-12-10).
  - Login: after one successful sign-in from the address, failed POSTs 1–4 returned 200 ("Invalid login attempt."), and POSTs 5 and 6 returned **429** with `Retry-After: 60` and "Too many attempts. Please try again later.".
  - Account creation: after one registration, `l9rate1`–`l9rate4` returned 302 (created); `l9rate5`/`l9rate6` returned **429**, and `SELECT` found **no** rows for them.
- **Identity lockout decision:** keep `lockoutOnFailure: false` (inherited). Test `InvalidLogins_UseGenericFeedback_AndInheritedPolicyDoesNotLockAccounts` shows 6 failures leave `AccessFailedCount` at 0 and the correct password still works, with identical generic feedback for wrong-password and unknown-email attempts.
  - Rationale: lockout lets an attacker lock out a known student, while the HTTP budget already bounds guessing for each source.
  - Revisit if distributed guessing is observed. That needs thresholds, lockout-specific tests and a non-enumerating message.
- **Known limits.**
  - Students behind one campus NAT share a budget.
  - Many-address attackers evade a per-IP budget.
  - In-process state is per instance; multiple instances need a shared or upstream limit.

## OPS-HTTP-LOG — metadata-only request diagnostics

- **Fields.** `RequestMethod | RequestPath | ResponseStatusCode | Duration`, `CombineLogs = true`. The emitted keys are `Method, PathBase, Path, StatusCode, Duration`.
- **Placement.** First in the pipeline, before `UseExceptionHandler`, so handled 500s and 429s are logged with their final status.
- **Excluded.** Query string, all request and response headers (including cookies), bodies and form fields.
- **Paths still carry route IDs** (for example `/Events/Registrations/12`). Treat logs as access-controlled. No sensitive values are placed in path segments.
- **Evidence.** `HttpLogging_RecordsMetadataOnlyFor200_429And500` captures GET `/Events` 200, POST `/Account/Login` 429 and GET fault 500. It asserts that the only state keys are the allowlist, and that the query value, password, anti-forgery token, cookie values, email and fault secret are absent.
- **Local Production console run** (published artifact, category enabled only through an environment variable, disposable DB, 2026-12-10):
  - 39 combined entries, for example `Method: POST | Path: /Account/Login | StatusCode: 429 | Duration: 1.5422`.
  - Status counts: 200 ×24, 302 ×7, 304 ×1, 403 ×1, 404 ×1, 429 ×4, 500 ×1.
  - A scan of the whole console output found 0 occurrences of the fictional password, the wrong-password values, the account email, `__RequestVerificationToken`, `Identity.Application` and `Password=`.
- **Correlation finding:** the *Reference* on the error page is the W3C trace ID.
  - With the default console formatter it does **not** appear in the log (0 matches), because scopes are off.
  - With `Logging:Console:IncludeScopes=true` the same check found 5 log lines carrying that `TraceId`.
  - Host requirement: the chosen sink must include scopes (or use a JSON/structured formatter), otherwise the reference cannot be correlated.
- **Host decision:** sink, readers, retention and protection: BLOCKED—HOST NOT SPECIFIED (Lesson 10 owner: host operator).

## OPS-DATA — participant data inventory and security events

| Data or association | Used for | Ordinary authorized audience | Exposure surfaces and retention question |
| --- | --- | --- | --- |
| `ApplicationUser.DisplayName`, `Email` | Account display, sign-in, roster | Account holder; owner Organizer (or dual-role) roster; Administrator user list | Roster page; Admin Users page; backups. Exports and screenshots must use fictional data (all Lesson 9 evidence does) |
| Role membership, login state | Authorization | Server; Administrators | Admin Users page; security events (IDs only). Who reviews grants? → identity authority |
| `Event.OrganizerId` | Ownership decisions | Server; management views | Security events contain Event IDs, not owner IDs; debug output is never enabled in production |
| `Registration` (UserId, EventId, CreatedAt) | Capacity, My Registrations, roster | Participant (own); owner Organizer | No history table; a cancelled Registration is deleted. Retention after an Event ends: BLOCKED—POLICY UNDECIDED |
| Administrator role actions | Privilege assignment | Administrators; incident reviewers | `OrganizerGrant` / `OrganizerRemove` security events |
| Backups, diagnostics, evidence | Recovery, verification | DBA, operators, reviewers | Rehearsal backup deleted after use; evidence in this repo is fictional or aggregate |

**Security-event schema (implemented in `Services/SecurityEvents.cs`, EventId 9001 `SecurityAction`).**
- Fields: `OccurredAtUtc | ActorId | Action | TargetType | TargetId | Outcome | TraceId`.
- The actor is always resolved on the server (`UserManager.GetUserId(User)` / the signed-in user), never taken from the form.

| Action | Where | Outcomes |
| --- | --- | --- |
| `OrganizerGrant`, `OrganizerRemove` | `AdminUsersController` | `Succeeded`, `Failed` |
| `AdminEventCancel` | `AdminController.CancelEvent` | `Succeeded`, `RefusedIneligibleStatus`, `RefusedStarted` |
| `ForeignRosterRead` | `EventsController.Registrations` (dual-role exception path) | `Succeeded` |
| `RosterRead` | `EventsController.Registrations` (foreign or missing Event) | `DeniedOrMissing` (one category, so the log does not reveal which) |

Evidence: `SecurityEvents_RecordBoundedServerResolvedMetadata_WithoutRosterOrSecrets` checks each action and outcome. It confirms that a forged `ActorId` form field is ignored, a refused cancel is never logged as `Succeeded`, every event has a trace ID, and no email, password or fault secret appears. Login failures are **not** yet logged as security events; "suspicious failed login activity" is visible only as 429s in the HTTP log (follow-up, owner: application maintainer).

## OPS-SUPPLY — dependency advisories and release provenance

| Item | Observation (2026-12-10) |
| --- | --- |
| SDK | 10.0.402 (also installed: 10.0.303, 10.0.401) |
| Advisory source | `https://api.nuget.org/v3/index.json` (reachable) |
| Finding before | `Microsoft.AspNetCore.Identity.EntityFrameworkCore` 10.0.13 and transitive `Microsoft.Extensions.Identity.Core` 10.0.13: **GHSA-47j5-f64q-w7xc / CVE-2026-136581, moderate, ASP.NET Core denial of service**, affected `>= 10.0.0, < 10.0.16` (build warning NU1902 since Lesson 4) |
| Decision | Patch within the same 10.0 line. `Microsoft.AspNetCore.Identity.EntityFrameworkCore`, `Microsoft.EntityFrameworkCore.SqlServer`, `Microsoft.EntityFrameworkCore.Design` and test `Microsoft.AspNetCore.Mvc.Testing` go 10.0.13 → 10.0.16; local tool `dotnet-ef` → 10.0.16. The Lesson 4 direct pin `System.Security.Cryptography.Pkcs` 9.0.21 was removed: EF Core SqlServer 10.0.16 now requires Pkcs ≥ 10.0.13 (the pin caused NU1605), and it resolves to 10.0.13 |
| Finding after | `dotnet list <project> package --vulnerable --include-transitive`: "no vulnerable packages" for both projects; build 0 warnings |
| Re-test | Full suite after the upgrade (see RTM.md, AC-010) |
| Not upgraded (reviewed) | 11.0.x packages (major line change, not required); `Microsoft.NET.Test.Sdk` 17.14.2 / `xunit.runner.visualstudio` 3.1.5 (patch updates, no advisory; deferred to avoid churn). Next review: Lesson 10 pre-deployment |
| Tracked release inputs | `git ls-files`: no secrets, dumps, publish output or exports; `artifacts/` and `publish/` are ignored |
| Local artifact | `dotnet publish -c Release` → `artifacts/CampusEvents-Release` (67 files) → `tar` → `artifacts/CampusEvents-Release.tar`, 83,912,192 bytes, **SHA-256 `d89fff7550bcc70487a1df4ba3b2b3f97a576bcbbe9bc01c0f4df27351f021d3`** (`certutil -hashfile … SHA256`). Built from the Lesson 9 working tree whose code is committed as "Lesson 09: Implemented and Verified"; the commit adds only documentation beyond the published code. A first publish (digest `8fb09d61…`) was superseded after the static-asset fix below. The publish output includes `appsettings.Development.json` (logging levels only, no secrets); it is inert under `Production` |
| CI artifact | [Run 48640031427](https://github.com/ChristianPoncedeLeon/CampusEvents/actions/runs/48640031427), triggered by `pull_request` on [PR #1](https://github.com/ChristianPoncedeLeon/CampusEvents/pull/1), 2026-12-10 20:26–20:37 UTC, `windows-2025`, .NET 10 SDK.<br>Source: PR head `ef4e174bbb143c97fa7273b38fc49a6ae60d94ea`. Build commit (`GITHUB_SHA`) is the PR's synthetic merge commit `0d64e549d30d6e3c47e2eaac71b831672e49c3a1` (lesson-09 merged into main); artifact `cems-release-0d64e549…` (28,195,764-byte ZIP; retained until 2026-12-24).<br>**SHA-256 `097CA203681C26F658A61F6C76862F0BF16DA942FF842080ECD4A65F99CB8D70`**, recomputed after `gh run download` and matching the step summary.<br>Tests 109/109 (TRX artifact `cems-test-results-48640031427`).<br>The CI ZIP and the local tar are different packagings, so their digests differ by design. **Lesson 10 promotes the CI artifact, not the local tar** |
| CI failure gate | [Run 48649994593](https://github.com/ChristianPoncedeLeon/CampusEvents/actions/runs/48649994593), `workflow_dispatch` on throwaway branch `ci-failure-gate-demo` (commit `6210909eec1341a9bd04bb259d883022d35a148c`, adding `CiFailureGateDemoTests` with `Assert.Equal(1, 2)`), 2026-12-10 21:19–21:30 UTC.<br>Result: conclusion `failure`. Restore and Build succeeded; the test step failed with `Failed! - Failed: 1, Passed: 109, Skipped: 0, Total: 110` (8 m 49 s; `Expected: 1, Actual: 2`).<br>`Upload test-results evidence` (`if: always()`) succeeded. **Publish, Package and Upload Release artifact were skipped**: the only artifact is `cems-test-results-48649994593` (66,858 bytes), and no `cems-release-*` artifact exists.<br>The branch was deleted afterwards and never merged |

**Static assets (Release build, local Production run, curl, 2026-12-10).**

- **Finding.** The inherited `app.UseStaticFiles()` ran before the `MapStaticAssets()` endpoints and served `site.css` itself.
  - Responses had no `Content-Encoding` even with `Accept-Encoding: br`, and no `Cache-Control` (9,138 bytes, ETag only).
  - The publish output contained `site.css.br` / `.gz`, but they were bypassed.
- **Correction (bounded).** Removed `UseStaticFiles()`: `wwwroot` holds only `css/site.css` and `favicon.ico`, both build-discovered assets, so there is no additional file-serving requirement. `MapStaticAssets()` + `.WithStaticAssets()` are kept.

| Request (after correction) | Observation |
| --- | --- |
| Rendered link | `/css/site.css?v=L8K1u2JcDiGE5b3tAaKx5j_sVGiJilWenjynHruGRT4` (query-string fingerprint from `asp-append-version`) |
| `Accept-Encoding: br, gzip` | 200, `Content-Encoding: br`, 1,773 bytes (−81 %), `Vary: Accept-Encoding`, `Cache-Control: no-cache` |
| `Accept-Encoding: gzip` | 200, `Content-Encoding: gzip`, 2,165 bytes |
| No encoding | 200, 9,138 bytes |
| `If-None-Match` with the ETag | 304 Not Modified |
| Filename-fingerprinted route `/css/site.1si38dydzt.css` | 200, br, `Cache-Control: max-age=31536000, immutable` |
| `favicon.ico` | 200 |

**Optional follow-up (not done):** reference `@Assets["css/site.css"]` in `_Layout` so pages use the immutable filename-fingerprinted URL. Today's query-string URL is revalidated (`no-cache`) and costs a 304 round trip. A browser Network-panel check (cold/warm cache) on the deployed host is PENDING — LESSON 10.

## OPS-RECOVERY — backup, restore and procedures

**Isolated restore rehearsal (2026-12-10, operator: student acting as DBA, instance `DBM-CPONCE-LG\SQLEXPRESS`).**
1. `BACKUP DATABASE CampusEventsDb ... WITH COPY_ONLY, INIT, CHECKSUM` ran at 15:54:27 (658 pages). `RESTORE VERIFYONLY ... WITH CHECKSUM` reported the backup set valid.
2. Restored to a separate database, `CemsL9Restore`, with `MOVE`; the live database was untouched.
3. Read-backs, source vs restore: Events 5/5, Registrations 0/0, AspNetUsers 3/3, AspNetUserRoles 2/2, Categories 3/3. Migration head `20261210191726_EnforceCategoryNameUniqueness` on both.
4. Integrity: orphan Registrations 0, Events without Category 0, Events over capacity 0, roles for unknown users 0. `IX_Categories_Name` and `IX_Registrations_UserId_EventId` present. `DBCC CHECKDB` clean.
5. Clean-up: `CemsL9Restore` dropped; the backup file was deleted through `xp_delete_file`, and `xp_fileexist` returned 0 afterwards.

**Isolated database-outage check (2026-12-10).**
- The published artifact ran in Production with `DefaultConnection` pointing at a non-existent instance (`.\CEMSNOSUCHINSTANCE`, `Connect Timeout=3`).
- `/Home/Privacy` (no database) returned 200. `/Events` returned 500 after about 4.1 s, showing the generic page with a Reference.
- The page contained no `SqlException`, instance name, `Server=` or stack frames. The server log recorded `Microsoft.EntityFrameworkCore.Database.Connection[20004]`.
- With scopes enabled, the Reference matched 5 server log lines, so the runbook's step A1.3 works.

Limitation: the Development data set is small. A real rehearsal uses the host's backup facility, ideally point-in-time, and measures restore duration against the RTO.

**Recovery targets:** RPO / RTO: BLOCKED—POLICY UNDECIDED. Owner: data owner with DBA.

**Procedures:** [Operations-SOP.md](Operations-SOP.md) (deployment), [Recovery-and-Incident-Response.md](Recovery-and-Incident-Response.md) (runbook + playbook).

**Tabletop: compromised Administrator (2026-12-10, roles: student as application operator, security owner, DBA and recorder; privacy owner not available).**

| Step | Decision / observation |
| --- | --- |
| Detection | The application emits `OrganizerGrant` (actor = target) and then `ForeignRosterRead` by the same actor ID. **No alerting exists yet**, so detection depends on someone reading the logs. Follow-up: an alert rule on the host sink |
| Containment | Another Administrator removes the role(s); the account is locked. Session invalidation is not immediate with default settings (security-stamp check every 30 min). Key-ring rotation is the fast but global option |
| Evidence | The security-event records contain only IDs and trace IDs. The roster itself is never copied. Custody: restricted folder plus hash |
| Escalation | The privacy owner receives the Event IDs whose rosters were read. Notification duty is undecided: BLOCKED—POLICY UNDECIDED |
| Gap found | Self-grant is allowed by design (Lesson 8). Preventing it needs independent role governance, recorded as a decision for the institution, not implemented |

## OPS-TIME — application-time policy

- CEMS evaluates eligibility with `TimeProvider.GetLocalNow()` and stores wall-clock `datetime2` without an offset.
- Test `Eligibility_UsesInjectedClockZoneAtExactStart` (UTC+09 clock zone, unlike the host) shows that 09:59 local allows Register and exactly 10:00 refuses it. The decision follows the injected clock's zone, not the host's.
- Existing Lesson 6–8 tests cover the exact-start boundary in the UTC−04 test zone.
- In production `TimeProvider.System` uses the **server's** zone, so the campus time-zone ID and DST rule (ambiguous and missing local hours) must be approved and then configured or converted explicitly.
- Until approved: **BLOCKED—POLICY UNDECIDED**. No institutional zone is invented. Security events use UTC (`OccurredAtUtc`).
- **Lesson 10 decision (2026-12-10).** The student, acting as policy owner for the course, chose **Atlantic Standard Time**, Windows ID `SA Western Standard Time` (UTC−04 all year).
  - Puerto Rico observes no daylight saving, so there are no ambiguous or missing local hours.
  - The offset matches the UTC−04 zone the automated tests already use.
  - App Service on Windows runs in UTC unless `WEBSITE_TIME_ZONE` is set, so the setting is mandatory (SOP Step D).
  - Status stays **NOT VERIFIED** until the live check is recorded: a displayed time and the exact-start refusal on the deployed URL.

## Readiness decision (Lesson 9 handoff)

| Control | Responsible owner | Evidence/location | Decision or outstanding action |
| --- | --- | --- | --- |
| HTTP/account abuse control | Application maintainer | Tests + curl (above) | Lab budget in place; production budget pending traffic data |
| Application and SQL privileges | Deployment operator / DBA | Privilege matrix, probe | Host must provide separate runtime and migration principals (Lesson 10) |
| Authentication sessions and key ring | Host security owner | Key/cookie/proxy policy, local restart check | Persistent protected key ring on the host; HTTPS/HSTS verification |
| Participant information | Data/privacy owner | Inventory, redaction tests | Retention/access policy undecided |
| Database recovery | DBA/backup operator | Rehearsal above | RPO/RTO undecided; host backup facility to be confirmed |
| Incident response | Security/operations owner | Playbook + tabletop | Contacts and notification duties undecided; alert rule to add |

**Decision:** the application-level controls are implemented and locally verified. The Release artifact is ready for the Lesson 10 deployment **once** these are resolved on the chosen host:
- runtime/migration principals (OPS-PRIV);
- persistent key ring and TLS (OPS-SECRETS);
- log sink (OPS-HTTP-LOG);
- time-zone policy (OPS-TIME).

`AC-012` remains PARTIAL.

## Lesson 10 — Azure host checks (to record on the live URL)

These controls depend on the real host and cannot be proven locally. Each row stays **NOT VERIFIED** until it is observed on the Web App's default domain (`https://<web-app>-<hash>.<region>-01.azurewebsites.net`).

| Control | Host check | Expected | Status |
| --- | --- | --- | --- |
| OPS-SECRETS (TLS) | HTTP request to the site; response headers | HTTP → HTTPS redirect (HTTPS Only); `Strict-Transport-Security` present; Identity cookie `Secure; HttpOnly; SameSite=Lax` | **PARTIAL (2026-12-12, curl).** `http://…/Events` → 301 to `https://`; `Strict-Transport-Security: max-age=2592000`; minimum TLS 1.2 on the Web App and the SQL server. The Identity cookie was not captured on the host (needs a signed-in request). Observation: the antiforgery cookie is `HttpOnly; SameSite=Strict` **without `Secure`** (ASP.NET Core default policy). It is only ever sent over HTTPS here because of HTTPS Only and HSTS; setting `options.Cookie.SecurePolicy = CookieSecurePolicy.Always` in `AddAntiforgery` would make that explicit |
| OPS-SECRETS (proxy) | Sign in and post a form | No redirect loop; antiforgery succeeds. App Service on Windows runs in-process behind IIS, which reports the original HTTPS scheme, so no `UseForwardedHeaders` is added | **VERIFIED (2026-12-12).** Every POST in the Step H walk-through (login, register, Category CRUD, grant, publish, register/cancel, admin cancel) succeeded without loops or antiforgery failures |
| OPS-ACCOUNT (client address) | Six quick bad logins from one browser, then one from a second network (phone hotspot) | The 6th from the first network is 429; the second network is not throttled. If both are throttled, the app sees a shared proxy address, and the limiter must be revisited before grading | NOT VERIFIED |
| OPS-SECRETS (key ring) | Sign in, restart the Web App, refresh | Still signed in | **VERIFIED (2026-12-12).** Restarted from the portal; the Administrator stayed signed in and the data remained |
| OPS-PRIV | `deploy/sql/02-verify-runtime-user.sql` | Runtime user DML only; schema authority absent; app works under it | **VERIFIED (2026-12-11).** Roles `db_datareader`, `db_datawriter`; DML 1; CREATE TABLE, ALTER SCHEMA, ALTER ANY USER, db_owner 0; the live app runs under `cems_runtime` |
| OPS-HTTP-LOG | App Service **Log stream** (temporary, filesystem application logging, turned off after the check) | Metadata-only entries; no connection string, password, cookie or email | NOT VERIFIED |
| OPS-TIME | Event Details time and an exact-start attempt | Times in AST (UTC−04) | NOT VERIFIED. `WEBSITE_TIME_ZONE = SA Western Standard Time` is set; the displayed times were not compared with AST during Step H |
| OPS-BOOTSTRAP | SOP Step E exit code | `0` and outcome `Created` | **VERIFIED (2026-12-12).** Exit 0, `Created`, parameters masked in the log |
| SQL network | SQL server **Networking** | Only the Web App outbound IPs (+ a temporary operator IP, removed afterwards); "Allow Azure services" off | **VERIFIED (2026-12-12).** Exactly `webapp-out-1` 4.236.44.87 and `webapp-out-2` 20.118.138.131, single addresses; no 0.0.0.0 rule. A first version used one range rule between the two IPs (about 270 million addresses); it was replaced. The operator IP rules were removed; `/Events` still 200 |
| Cost | Cost Management after 24 h | $0.00 for F1; about 4.90 USD/month for the Basic SQL database, from the student credit | NOT VERIFIED (needs 24 h of billing data) |

## Lesson 10 — local production rehearsal (2026-12-10)

The same steps the Azure procedure uses (SOP Steps B, C and E), rehearsed on a disposable database `CemsL10Rehearsal` on `.\SQLEXPRESS`. The database was dropped afterwards; the Development database is unchanged (5 Events).

| Step | Observation |
| --- | --- |
| Generate idempotent script (`dotnet ef migrations script --idempotent`, release commit) | 437 lines, 4 migrations, 11 tables. No `DROP TABLE`, no seed rows. The single `DROP CONSTRAINT` is EF's default-constraint removal before `ALTER COLUMN [Categories].[Name]` |
| Apply with `sqlcmd -b` **without** `-I` | **Failed** (`Msg 1934`, `QUOTED_IDENTIFIER`) at the filtered unique index. Only the first migration had committed (each migration is its own transaction). The SOP was corrected to require `-I` and to avoid the portal Query editor (`GO` separators) |
| Apply with `sqlcmd -b -I` on a fresh database, twice | Run 1: exit 0, 0 errors, 4 history rows, 11 tables, 0 roles/users/Categories/Events. Run 2: exit 0, 0 errors, no change (idempotent) |
| Runtime user (`WITHOUT LOGIN` locally, because this instance accepts Windows authentication only) + `deploy/sql/02-verify-runtime-user.sql` | Roles `db_datareader`, `db_datawriter`. SELECT/INSERT/UPDATE/DELETE = 1; CREATE TABLE, ALTER SCHEMA, ALTER ANY USER, db_owner = 0. Head `20261210191726_EnforceCategoryNameUniqueness` (10.0.16) |
| `01-create-runtime-user.sql` guard, run in `master` | Refused with `Msg 50001 Wrong database` |
| Published Release `bootstrap-administrator`, Production | Email missing → exit 2. Weak password → exit 1, nothing written. Valid → exit 0, `Created`. Re-run → exit 0, `AlreadyAdministrator`. Output contained the user id and outcome only (email and password: 0 occurrences) |
| Published Release served in Production (Kestrel, local) | `/Events` 200 with the catalog heading and **no** sample Events (no seeding outside Development). Administrator login 302 → `/Events`. `/Admin/Events` 200, `/AdminUsers` 200. Anonymous `/Admin/Events` 302 → login. Missing Event 404 |

**Limitation.** Locally, the app ran under Windows authentication, not under a SQL-authenticated `cems_runtime` login, so "the app works under the runtime user" is proven on Azure (SOP Step C/D), not here.
