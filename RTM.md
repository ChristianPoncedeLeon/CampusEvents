# CEMS Requirements Traceability Matrix (RTM) — Project 1 acceptance evidence

Acceptance baseline: approved Project 1 SRS v1.4.0 (including CR-005), `AC-001`–`AC-013`. Operational controls that the SRS does not number are kept separately in [Production-Readiness.md](docs/Production-Readiness.md).

## Requirement status legend

- PLANNED: requirement-related implementation is scheduled.
- DEFERRED: requirement-related work has an explicit approved deferral.
- PARTIAL: only part of the required scope is complete or supported by observed results.
- IMPLEMENTED—UNVERIFIED: implementation exists; the relevant observed check is outstanding.
- VERIFIED FOR LESSON SLICE: a bounded behavior has been observed successfully.
- FAILED: an executed check did not meet its expected result.

Pending procedures go in the verification/evidence field, and their observed results are entered after execution.

## Inherited records (original provenance preserved)

| Lesson | Record | Date / environment | Automated result at the time | Commit |
| --- | --- | --- | --- | --- |
| 1–2 | [traceability.md](docs/traceability.md) | 2026-11-24, `.\SQLEXPRESS`, net10.0 | 25/25 | `0b4647b` (realigned on lesson-04) |
| 3 | [lesson-03-traceability.md](docs/lesson-03-traceability.md) | as recorded | as recorded | `2d59123` |
| 4 | [lesson-04-traceability.md](docs/lesson-04-traceability.md) | as recorded | as recorded | `0b4647b` |
| 5 | [lesson-05-traceability.md](docs/lesson-05-traceability.md) | 2026-12-10 | 36/36 | `02a3e4f` |
| 6 | [lesson-06-traceability.md](docs/lesson-06-traceability.md) | 2026-12-10 | 56/56 | `37f0265` |
| 7 | [lesson-07-traceability.md](docs/lesson-07-traceability.md) (includes the manual SQL lock-gate demo: Register waited 6.5 s behind a held `UPDLOCK, HOLDLOCK`, then succeeded; final 2 Registrations / Capacity 2) | 2026-12-10 | 69/69 | `61a9da6` |
| 8 | [lesson-08-traceability.md](docs/lesson-08-traceability.md) | 2026-12-10 | 90/90 | `975345a` |

These files are kept unchanged. The Lesson 9 rows below are new records and do not replace them.

## Evidence context (Lesson 9)

| Field | Value |
| --- | --- |
| Date | 2026-12-10 |
| Environment | Windows 11 workstation; .NET SDK 10.0.402; `net10.0`; ASP.NET Core Identity / EF Core 10.0.16; SQL Server 2025 Express 17.0.1165.4 (`.\SQLEXPRESS`; LocalDB not installed) |
| Automated tests | `CEMS_TEST_SQLSERVER=Server=.\SQLEXPRESS;Database=master;…`, so each test gets a GUID database from the real migrations and drops it. `FakeTimeProvider` fixed at 2026-04-15 16:00Z in a custom UTC−04 zone (local 12:00), except the UTC+09 zone test |
| Commands | `dotnet build` (0 warnings, 0 errors); `dotnet test … --list-tests` (109 discovered); `dotnet test` |
| Automated result | **109 discovered / 109 executed / 109 passed / 0 failed / 0 skipped** (6 m 32 s; rerun after the static-asset correction: see AC-010). 0 fixture databases left behind |
| Manual environments | Published Release artifact run with `ASPNETCORE_ENVIRONMENT=Production` against disposable `CemsL9Err` (fictional accounts) and `CemsL9Perf` (500 Events / 2,000 Registrations), both dropped afterwards. The Development database `CampusEventsDb` was only read (COPY_ONLY backup) |
| Commit | Branch `lesson-09`, commit "Lesson 09: Implemented and Verified" (parent `975345a`) |

## Lesson 9 automated additions (19 discovered cases)

| Test (cases) | Boundary | Observed |
| --- | --- | --- |
| `Interleaving_EditStartVersusPublish_DecidesOnCommittedState` (2: edit-first, publish-first) | Publish joins the Event-row lock | Request observed blocked through `sys.dm_exec_requests` (`LCK_M_*`, blocking session = holder). Edit-first: refused, status Draft, start unchanged from the committed edit. Publish-first: Published; a later real Edit applies Published rules |
| `Interleaving_EditStartVersusOrganizerCancel_DecidesOnCommittedState` (2) | Organizer Cancel joins the lock; owner-scoped | Edit-first: refused, Published, owner retained. Cancel-first: Cancelled; a later Edit is refused and all fields are unchanged |
| `Interleaving_EditStartVersusAdminCancel_DecidesOnCommittedStateAndKeepsPageState` (2) | Admin cancel joins the lock; Administrator-only; page state | Organizer-only POST → AccessDenied, no change. Both orders keep `page=2&pageSize=25` and `OrganizerId` |
| `Interleaving_EditStartVersusRegistrationCancel_ChecksLockedStartAndOwnedRow` (2) | Participant cancel locks the Event, then rechecks the owned row and start | Foreign Registration ID → 404, row kept. Edit-first: refused, row kept. Cancel-first: row removed; a subsequent Capacity 2→1 Edit is accepted because the count is now 1 |
| `Interleaving_RegisterVersusEventCancellation_NeverRegistersForCancelledEvent` (2) | Register vs lifecycle status change | Cancel-first: Register unavailable, 0 rows. Register-first: 1 row; the later cancel succeeds; a further Register is refused; count ≤ Capacity |
| `Eligibility_UsesInjectedClockZoneAtExactStart` (2: 09:59, 10:00) | Application-time policy | A UTC+09 clock zone unlike the host: 09:59 allowed, exactly 10:00 refused |
| `AccountPosts_RateLimit_AllowsRefusesAndIsolatesPartitions` | Account-form budget | Allowed → generic invalid login → 429 with message and `Retry-After` ≥ 1. Register budget exhausted → 429 with no user row. Another address unaffected |
| `AccountPosts_RateLimit_ReplenishesAfterWindow` | Recovery | 429, then normal sign-in after `Retry-After` (1 s test window) |
| `RateLimitPolicy_AppliesOnlyToAccountFormPosts` | Policy scope | Endpoint metadata: `account-post` on Account Login/Register POST only. Event registration POSTs not throttled |
| `InvalidLogins_UseGenericFeedback_AndInheritedPolicyDoesNotLockAccounts` | Identity lockout decision | 6 failures leave `AccessFailedCount` 0 and `LockoutEnd` null; unknown email gets the same message; the correct password works |
| `UnexpectedFault_NonDevelopment_ReturnsGenericError500_WhileExpectedRefusalsKeepTheirResponses` | `NFR-SEC-005` | GET and POST faults and direct `/Home/Error` → 500, generic page, `no-store`, no exception, secret or stack. 404, Login challenge and AccessDenied 403 unchanged |
| `HttpLogging_RecordsMetadataOnlyFor200_429And500` | Metadata-only HTTP log | Entries for 200/429/500. Keys limited to `Method, PathBase, Path, StatusCode, Duration`. Query value, password, token, cookie values, email and fault secret absent |
| `SecurityEvents_RecordBoundedServerResolvedMetadata_WithoutRosterOrSecrets` | Security events | DeniedOrMissing roster read, dual-role ForeignRosterRead, OrganizerGrant (forged ActorId ignored), Admin cancel refused vs succeeded. Trace IDs present; no emails or secrets |

Test-only support (`Lesson09TestSupport.cs`): a capturing logger sink, a remote-address startup filter that the test host installs to simulate separate client networks, and a fault controller under `/__test-only/fault`. None of these is part of the application.

## Lesson 10 — deployment records

Deployment paths selected: **manual** (first release) and **hybrid** (GitHub Actions CD). Automated IaC and the AI-agent path were not executed. Hosting: Azure App Service (Windows, .NET 10, Free F1, West US 3) + Azure SQL Database (Basic, South Central US). Live URL: <https://cems-cponce-01-eveec2ftasgdcrhk.westus3-01.azurewebsites.net>. Procedure: [Operations-SOP](docs/Operations-SOP.md#azure-for-students-procedure-lesson-10).

| Field | Value |
| --- | --- |
| Date | 2026-12-10 |
| Branch / baseline | `lesson-10` from `main` at `a1adac2` (PR #1 merge). Baseline before changes: 109/109 passed (6 m 32 s) |
| Automated result after Lesson 10 changes | **117 discovered / 117 executed / 117 passed / 0 failed / 0 skipped** (6 m 54 s; `.\SQLEXPRESS` via `CEMS_TEST_SQLSERVER`); build 0 warnings, 0 errors; 0 fixture databases left behind |
| Local production rehearsal | Idempotent script, runtime-user permissions, `bootstrap-administrator` and a Production smoke test on a disposable database: see [Production-Readiness](docs/Production-Readiness.md#lesson-10--local-production-rehearsal-2026-12-10) |
| Azure deployment | **EXECUTED 2026-12-11/12.** Manual release of the CI ZIP from [run 48912306780](https://github.com/ChristianPoncedeLeon/CampusEvents/actions/runs/48912306780) (commit `01ee22b`, SHA-256 `154CB048…EFE168`). Then the first hybrid release by merging [PR #2](https://github.com/ChristianPoncedeLeon/CampusEvents/pull/2) (`ddea4f3`): [CEMS Azure Deploy run 48922307573](https://github.com/ChristianPoncedeLeon/CampusEvents/actions/runs/48922307573). CI 117/117 passed; ZIP SHA-256 `a958a76882099188bfc2625ce4221ddf0590bfed97be2842304a2f85d42ec298` verified; OIDC login, deploy and `/Events` smoke test succeeded. Full record: [Operations-SOP evidence](docs/Operations-SOP.md#lesson-10-deployment-evidence) |

### Lesson 10 automated additions (8 discovered cases)

| Test (cases) | Boundary | Observed |
| --- | --- | --- |
| `FreshDatabase_CreatesRolesAndAdministrator_WhoCanSignInAndReachOversight` | Production Administrator bootstrap on an empty migrated database (Production environment host) | Roles Administrator + Organizer created. Account has exactly the Administrator role and the configured display name. The real login form → 302. `/Admin/Events` 200. One security event `Created`. No email or password in any log entry |
| `SecondRun_IsIdempotent_AndNeverChangesTheExistingPassword` | Re-run safety | Row counts unchanged. The original password still valid; the second password rejected. Outcome `AlreadyAdministrator` |
| `ExistingParticipant_IsPromoted_WithoutAPassword` | Promote an existing account | Administrator role added; display name kept; outcome `PromotedExisting` |
| `MissingOrWeakSettings_FailClosed_AndWriteNothing` (4: no email, no password for a new account, too short, no upper-case) | Fail closed | Exit codes 2/2/1/1. **0 roles, 0 users, 0 memberships** (transaction rolled back). No success event. Password absent from logs |
| `CommandIsRecognized_OnlyByItsExactName` | Command trigger | Exact name (case-insensitive) recognized among other arguments; empty and partial names ignored |

### Deployed-URL acceptance (Lesson 10 Manual verification)

| Scenario | Expected result | Observed evidence |
| --- | --- | --- |
Executed by the student on 2026-12-12 on the live URL after the hybrid release (SOP Step H, Parts 1–9; all passed). Test accounts were made-up (`*@cems.test`); no real participant data.

| Scenario | Expected result | Observed evidence |
| --- | --- | --- |
| Public catalog and Details (`UC-001`) | HTTPS; eligible Events; preserved filters and 10/25/50 paging | **PASSED.** Only Published future Events listed (the cancelled Event hidden); title search, Category filter, page size and Clear worked; Details showed remaining capacity. HTTP → HTTPS 301; HSTS present (checked with curl) |
| Account registration, login, logout (`UC-002`) | Participant account works; protected pages redirect | **PASSED.** New accounts registered and signed in; Participant Area opened; after logout `/Registrations/Mine` redirected to Login. Anonymous `/Admin/Events` → 302 to Login (curl) |
| Participant registration and cancellation (`UC-003`, `UC-004`) | Correct eligibility, capacity and persistence after refresh | **PASSED.** Capacity-2 Event: register → 1 remaining; cancel in My Registrations → 2 remaining; re-register → 1 remaining |
| Organizer management and foreign ownership (`UC-005`, `UC-006`) | Authorized mutations; foreign roster refused; Organizer+Administrator read exception | **PASSED** for owned Events: draft created, edited, published; a draft deleted; a published Event cancelled; the registrations view showed the Participant, 1 registered and 1 remaining. Foreign-roster refusal and the dual-role read exception were not repeated on the host (covered by the Lesson 8 tests) |
| Administrator and dual-role workflows (`UC-007`, `UC-008`) | Organizer grant/remove; Category CRUD; cross-owner list, paging and cancellation preserving the owner | **PASSED.** Category create, edit and delete; Organizer access granted; Administrator Event Oversight listed all owners, page size changed, and a published Event was cancelled |
| Rejected mutation | No unauthorized or partial write | Not repeated on the host (covered by the refusal and interleaving tests). Missing Event → 404 (curl) |
| Normal redeploy/restart | Persisted records remain; signed-in session survives (key ring) | **PASSED.** Web App restarted from the portal; after refresh the Administrator was still signed in and all Events remained. The records also survived the hybrid redeploy |
| Runtime SQL authority | Required DML works; schema authority absent | **PASSED.** `02-verify-runtime-user.sql` on `cemsdb`: DML 1, schema authority 0; the app runs under `cems_runtime` |
| Recovery rehearsal | Azure SQL point-in-time restore to a separate database, or documented blocker | NOT EXECUTED on Azure. A restore would create a second billed Basic database; the local backup/restore rehearsal from Lesson 9 stands |

## Requirement and acceptance records (Lesson 9)

| Requirement / Reference | Implementation / Artifact | Verification / Evidence | Status | Notes |
| --- | --- | --- | --- | --- |
| `UC-001`, `FR-SRH-001`–`FR-SRH-009`, `AC-001` | `EventsController.Index`/`Details`, `EventSearchViewModel`, Razor views | Inherited catalog tests pass (pagination 10/25/50, normalization, empty state, malformed query). Query review: filter → `CountAsync` → `OrderBy(Start).ThenBy(Id)` → `Skip/Take` → projection, all before materialization. Release run on 500 Events: `?pageSize=50&page=8` shows "Showing 351–400 of 400", "Page 8 of 8" | PARTIAL | Deployed browse PASSED (Lesson 10). Browser keyboard/visual checks pending |
| `UC-002`, `FR-ACC-001`–`FR-ACC-007`, `AC-002` | `AccountController` + Identity; rate-limited POSTs | Inherited authentication tests plus the 4 Lesson 9 account tests pass. Release run: register → 302, login → 302, Identity cookie `HttpOnly`, AccessDenied 403 | PARTIAL | Deployed register/login/logout PASSED (Lesson 10). Browser checks pending |
| `UC-005`, `FR-EVT-001`–`FR-EVT-011`, `BR-EVT-001`–`BR-EVT-010`, `AC-003` | Event forms; Publish/Cancel/Edit/Delete now all decide under `EventWriteLock` | Inherited lifecycle tests plus 4 interleaving cases pass. Owner check after the lock; dual-role gets no cross-owner Organizer cancel | PARTIAL | Deployed lifecycle PASSED (Lesson 10). Keyboard/browser matrix pending |
| `UC-003`, `UC-004`, `FR-REG-001`–`FR-REG-008`, `AC-004` | `RegistrationService` (uses `EventWriteLock`), `RegistrationsController.Cancel` (locked) | Inherited registration tests plus 4 interleaving cases pass | PARTIAL | Deployed register/cancel/re-register and restart PASSED (Lesson 10). Keyboard/browser matrix pending |
| `BR-REG-002`–`BR-REG-004`, `BR-EVT-009`, `BR-CAT-001`–`BR-CAT-002`, `AC-005` | Unique indexes, FK Restrict, Event-row transactions | `CompetingRequests_ForLastSeat_OnlyOnePersists`, `RegisterAndCapacityEdit_*` (3 cases), category tests and the forced-schedule interleavings (DMV-observed blocking) pass. Lesson 7 manual lock gate retained from its original record | VERIFIED FOR LESSON SLICE | Selected schedules only, not every interleaving |
| `UC-006`, `FR-REG-009`, `FR-REG-010`, `AC-006` | `EventsController.Registrations` (+ security events) | Lesson 8 role/scope tests pass; Lesson 9 security-event test confirms the denial path logs no roster | PARTIAL | Deployed registrations view PASSED (Lesson 10). Keyboard/browser matrix pending |
| `UC-007`, `UC-008`, `FR-ADM-001`–`FR-ADM-007`, `AC-007` | Admin controllers; locked `CancelEvent`; grant/remove events | All Lesson 8 admin tests plus Admin interleavings pass | PARTIAL | Deployed Category CRUD, Organizer grant and oversight cancel PASSED (Lesson 10). Keyboard/browser matrix pending |
| `NFR-REL-001`, `AC-008` | EF Core persistence, migrations | Release run: data and session survived an application restart. Backup → separate restore matched counts and migration head | VERIFIED | Deployed: records and session survived a Web App restart and a redeploy (Lesson 10) |
| SRS §11, `NFR-SEC-005`, `AC-009` | `UseExceptionHandler("/Home/Error")`; `Error()` sets 500, no-store; neutral `Error.cshtml` with a Reference and a link to Events | Fault test passes. Manual (Production, `dotnet run --no-launch-profile`, disposable DB): a temporary throw in `HomeController.Index` gave 500, the generic page, `no-store`, and none of exception type/message/controller/path/`Server=`/stack; the throw was removed and the diff checked. DB-outage run: 500 generic, Privacy 200 | VERIFIED FOR LESSON SLICE | Expected refusals keep 200/302/403/404/429 |
| `AC-010` | `tests/CampusEvents.Tests/` | 109/109 passed, including capacity, authorization, interleaving, limiter and diagnostics cases. Final rerun after the static-asset change: 109/109 passed (6 m 34 s), 0 fixture databases left. CI on GitHub's `windows-2025` runner with LocalDB: 109/109 passed (see AC-012) | VERIFIED FOR LESSON SLICE | |
| `NFR-SEC-001` | Role attributes, owner predicates, locked owner checks | Direct-route tests (AdminRoutes ×4, oversight, links, interleaving AccessDenied) pass | VERIFIED FOR LESSON SLICE | |
| `NFR-SEC-002` | ASP.NET Core Identity hashing; generic login message | Identity stores only `PasswordHash`; generic message for unknown vs wrong password (test); lockout decision recorded | VERIFIED FOR LESSON SLICE | |
| `NFR-SEC-003` | `[ValidateAntiForgeryToken]` on every POST; tokens via Tag Helpers | Audit: every `[HttpPost]` in Account/Events/Registrations/Admin/AdminUsers/AdminCategories carries `[ValidateAntiForgeryToken]`, and GET actions are read-only. Missing-token tests (Admin cancel, Register, Logout) pass | VERIFIED FOR LESSON SLICE | |
| `NFR-SEC-004` | User secrets; no secrets in tracked files; host-provided production settings | `git ls-files`/`git grep` review clean; seeding gated to Development. Host: the connection string lives only in App Service app settings; GitHub holds OIDC identifiers only (no client secret, no publish profile); the deploy workflow never sees a SQL connection string | VERIFIED | |
| `NFR-PER-001` | Public browse/Details | Release artifact, Production mode, local single user, `CemsL9Perf` (500 Events, 400 Published, 2,000 Registrations), curl, 10 warm requests each: browse default mean 0.013 s (max 0.057); 50/page last page 0.011 s (0.021); search + Category 25/page 0.010 s (0.038); Details with 50 Registrations 0.012 s (0.041) | PARTIAL | Far below ~2 s. The environment is not the approved one, and browser render time is not included. Repeat on the host |
| `NFR-PER-002` | Composed `IQueryable` | Code review (above). EF command log (Development, 2026-12-10, `GET /Events?search=Night&pageSize=10&page=1`): `SELECT COUNT(*) … WHERE [Status] = 1 AND [StartDateTime] > @now AND ([Title] LIKE … OR [Location] LIKE …)`, then the page query `ORDER BY [StartDateTime], [Id] OFFSET @p ROWS FETCH NEXT @p4 ROWS ONLY`. Filtering, counting, ordering and paging all run in SQL Server. Administrator list reviewed: all-owner/all-status `CountAsync`, then ordered `Skip/Take` with `Include` (no N+1) | VERIFIED FOR LESSON SLICE | |
| `NFR-USA-001`–`NFR-USA-004` | Role navigation, feedback, confirmations | Server-side feedback asserted in tests | PARTIAL | Browser task matrix NOT EXECUTED (requires the student in two browsers) |
| `NFR-ACC-001`–`NFR-ACC-003` | Labels, headings, paging state | Markup reviewed in earlier lessons | PARTIAL | Keyboard pass NOT EXECUTED |
| `NFR-REL-002`, `NFR-REL-003` | Validation, authorization, transactions | Refusal tests assert unchanged rows; interleavings assert committed state | VERIFIED FOR LESSON SLICE | |
| `NFR-COM-001`, `NFR-COM-002` | Responsive Razor + `site.css` | — | PARTIAL | Two browsers and viewport widths NOT EXECUTED |
| `AC-011` | Combined quality checks | Security/reliability observed (above) | PARTIAL | Usability, accessibility and compatibility browser checks outstanding |
| `AC-012` | Release artifact; CI workflow `.github/workflows/cems-ci.yml` | Local Release tar SHA-256 `d89fff7550bcc70487a1df4ba3b2b3f97a576bcbbe9bc01c0f4df27351f021d3` (see Production-Readiness, OPS-SUPPLY). **CI (2026-12-10):** [PR #1](https://github.com/ChristianPoncedeLeon/CampusEvents/pull/1), [CEMS CI run 48640031427](https://github.com/ChristianPoncedeLeon/CampusEvents/actions/runs/48640031427) on `windows-2025`; LocalDB started; Release build; tests **109/109 passed** (8 m 38 s; TRX counters: total 109, executed 109, passed 109, failed 0); published, zipped and uploaded. The **Release ZIP SHA-256 `097CA203681C26F658A61F6C76862F0BF16DA942FF842080ECD4A65F99CB8D70`** was recomputed locally from the downloaded artifact and matches. **Failure gate (2026-12-10):** [run 48649994593](https://github.com/ChristianPoncedeLeon/CampusEvents/actions/runs/48649994593) (`workflow_dispatch` on throwaway branch `ci-failure-gate-demo`, commit `6210909`, which added a test asserting `Assert.Equal(1, 2)`). Test step failed: 1 failed, 109 passed, 110 total; the test-results TRX still uploaded; Publish, Package and Upload Release were **skipped**; only `cems-test-results-48649994593` exists, with no release artifact. The branch was then deleted and nothing from it was merged. **CD (2026-12-12):** [CEMS Azure Deploy run 48922307573](https://github.com/ChristianPoncedeLeon/CampusEvents/actions/runs/48922307573) on merge `ddea4f3`: CI 117/117, ZIP SHA-256 `a958a768…2ec298` verified, OIDC login, deploy and live `/Events` smoke test passed. Schema applied from the reviewed idempotent script (head `20261210191726_EnforceCategoryNameUniqueness`) | VERIFIED | Live URL in `README.md` |
| `AC-013` | Root `README.md` | Rewritten with layout, versions, user-secrets keys, DB/test commands, final-seat procedures, release commands and links to the operational docs | IMPLEMENTED—UNVERIFIED | Reviewer walk-through pending |

## Not yet executed (owner: student unless stated)

- Browser keyboard, focus and screen-reader-label pass. Two current desktop browsers with versions recorded. Laptop and mobile widths (`NFR-USA-*`, `NFR-ACC-*`, `NFR-COM-*`).
- Lesson 10 host checks still open: rate limiting from a second network, Log stream review, Identity cookie flags inspected on the host, and an Azure point-in-time restore (see [Production-Readiness](docs/Production-Readiness.md#lesson-10--azure-host-checks-to-record-on-the-live-url)).
- Demo and code-walkthrough videos on the live URL (capstone deliverables).
