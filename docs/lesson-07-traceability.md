# CEMS Lesson 7 — Working Traceability Evidence

Date: 2026-12-10
Lesson document: Lesson 07 v2.6.0 (revision 2026.11.09.1)
Branch / commit: lesson-07 / see `git log` (commit "Lesson 07: Implemented and Verified")
Application / test target: net10.0
Database environment: Development on local SQL Server Express (`.\SQLEXPRESS`); tests on per-test GUID-named databases on the same instance via `CEMS_TEST_SQLSERVER` (LocalDB is not installed)
Test clock: `FakeTimeProvider` fixed at 2026-04-15 16:00:00Z in a custom UTC−04 zone (application-local 12:00:00)
Automated results: 69 discovered / 69 executed / 69 passed / 0 failed / 0 skipped (18 catalog/Details + 8 authentication + 3 Registration service + 40 Organizer/Registration HTTP cases); 0 fixture databases left behind
Build: 0 errors; the 4 existing NuGet advisory warnings (NU1902) for Identity packages 10.0.13 remain
Migration: `20261210185907_AddParticipantRegistrations` inspected and applied to Development — `Registrations` table, `FK_Registrations_AspNetUsers_UserId` and `FK_Registrations_Events_EventId` (Restrict, shown by SQL Server as NO_ACTION), `IX_Registrations_EventId`, unique `IX_Registrations_UserId_EventId`; `Down()` drops the table; 5 existing Events retained
Manual observations: HTTP-level checks with curl against `dotnet run` in Development, using two disposable Participant accounts, the seeded Organizer, and a disposable Capacity-2 Event; all disposable rows and accounts removed afterwards; browser checks pending

| Requirement / Reference | Implementation / Artifact | Verification / Evidence | Status | Notes |
| --- | --- | --- | --- | --- |
| `UC-003`; `FR-REG-001`–`FR-REG-005`; `BR-REG-001`–`BR-REG-004` | `Registration`, `RegistrationService`, protected Register POST, unique index, Event-row `UPDLOCK, HOLDLOCK` transaction | `SameUser_CannotRegisterTwice`, `CompetingRequests_ForLastSeat_OnlyOnePersists`, `DraftEvent_IsUnavailable`, `Register_ValidPost_PersistsAndConfirms`, `Register_DraftPost_ExplainsUnavailability`, `Register_RequiresAuthenticationAndAntiforgery` passed. Development: A registered ("Registration confirmed."), duplicate refused, B took the last place, third user got "No places are currently available.", Draft register redirected to catalog with alert, GET Register 404 | VERIFIED FOR LESSON SLICE | |
| `UC-004`; `FR-REG-006`–`FR-REG-008`; `BR-REG-005`–`BR-REG-006` | `Mine`, owner-scoped Cancel, derived counts | `OwnCancellation_DoesNotDeleteAnotherUsersRegistration` passed. Development: Mine listed only the user's own row; A cancelling B's Registration ID → 404 with row kept; A's own cancel → success message and place released | PARTIAL | Exact-start and Cancelled-Event cancellation not yet exercised (exercise); Cancel vs. start-time Edit race deferred to Lesson 9 |
| `FR-SRH-004`; `FR-SRH-008` | `EventDetailsViewModel`, persisted counts; Published/Cancelled Details | `Details_PublishedEvent_ProvidesCurrentAvailabilityModel` and retained `Details_DraftOrMissing_ReturnsEventNotFoundWith404` passed; HTTP test asserts current 1 / remaining 29; anonymous Development Details shows "Login to Register" | VERIFIED FOR LESSON SLICE | Catalog predicates and 10/25/50 paging unchanged (17 catalog cases pass) |
| `FR-EVT-011`; `BR-EVT-008` | Transactional `DeleteConfirmed` with Registration existence check | `DraftDelete_WithRegistration_IsRefused` passed; Development: a test Registration on seeded Draft 3 blocked deletion ("This Draft Event cannot be deleted while current Registrations exist."), Event and Registration kept | VERIFIED FOR LESSON SLICE | |
| `FR-EVT-004`; `FR-EVT-006`; `BR-EVT-009` | Locked Edit POST with current-count Capacity floor | `PublishedCapacity_BelowCurrentCount_IsRejected`, `RegisterAndCapacityEdit_OrderedWritesPreserveInvariant` ×2, `RegisterAndCapacityEdit_CompetingPostsPreserveInvariant` passed; all Lesson 5–6 Edit tests still pass; Development Capacity 2→1 with 2 Registrations refused with field error | VERIFIED FOR LESSON SLICE | |
| `NFR-REL-001`–`NFR-REL-003`; `AC-005`; `AC-009` | SQL Server constraints, Event-row lock, controlled outcomes | Final-seat and Register/Edit competition tests; two-session lock demo in Development: SQL session held `UPDLOCK, HOLDLOCK` on Event 10 from 15:02:45 to commit at 15:02:53; Register POST sent 15:02:47 waited 6.5 s, then succeeded; final rows 2 Registrations / Capacity 2 | PARTIAL | Lifecycle commands (Publish/Cancel) do not yet join the lock protocol — Lesson 9 |
| `AC-004` | Participant Register, Mine, Cancel | End-to-end HTTP flow in Development as above | IMPLEMENTED—UNVERIFIED | Browser keyboard/focus/layout checks pending |
| `AC-010` | Cumulative suite | 69/69 passed | PARTIAL | |
| `FR-ACC-006` | Participant/Organizer authorization | Anonymous Register → Login; tokenless → 400; foreign cancel → 404; Organizer tests retained | PARTIAL | Administrator scope comes in Lesson 8 |

Development cleanup: disposable Event `L7Smoke` (Id 10), its Registrations, the Draft-3 test Registration, and accounts `l7a@campus.local` / `l7b@campus.local` were removed. Development holds 5 Events and 0 Registrations.

Not yet executed: browser accessibility/responsive checks; `CancelledEvent_IsUnavailable` and the exact-start exercises (listed as independent exercises in the lesson).
