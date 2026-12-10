# CEMS Lesson 6 — Working Traceability Evidence

Date: 2026-12-10
Lesson document: Lesson 06 v2.4.0 (revision 2026.11.09.1)
Branch / commit: lesson-06 / see `git log` (commit "Lesson 06: Implemented and Verified")
Application / test target: net10.0
Database environment: Development on local SQL Server Express (`.\SQLEXPRESS`); tests on per-test GUID-named databases on the same instance via `CEMS_TEST_SQLSERVER` (LocalDB is not installed)
Test clock: `FakeTimeProvider` fixed at 2026-04-15 16:00:00Z in a custom UTC−04 zone (application-local 12:00:00)
Automated results: 56 discovered / 56 executed / 56 passed / 0 failed / 0 skipped (17 catalog + 8 authentication + 31 Organizer cases); 0 fixture databases left behind
Build: 0 errors; 4 NuGet advisory warnings (NU1902, GHSA-47j5-f64q-w7xc) for Identity packages 10.0.13 — unchanged from Lesson 5
Manual observations: HTTP-level checks with curl (cookie jar + antiforgery tokens) against `dotnet run` in Development as the seeded Organizer, using disposable Events (removed afterwards); browser checks pending

| Requirement / Reference | Implementation / Artifact | Verification / Evidence | Status | Notes |
| --- | --- | --- | --- | --- |
| `UC-005`, `FR-EVT-007`, `BR-EVT-002` | `EventsController.Publish`, Manage POST form, injected clock | `Publish_OwnedFutureDraft_UpdatesStateAndPublicDiscovery`, `Publish_RejectedStatesOrTimes_NeverWrite` ×4 (published, cancelled, exact start, past start), `Lifecycle_ForeignOwnerCannotMutate(Publish)` passed; Development Publish → 302 Manage, repeat Publish refused with "Only a Draft Event can be published." | VERIFIED FOR LESSON SLICE | |
| `FR-EVT-008`, `BR-EVT-005`, `FR-SRH-001–002`, `FR-SRH-009` | Inherited Index `search/categoryId/page/pageSize` query | Publish test checks search + Category + pageSize=25 before/after Publish and Cancel; all 17 catalog cases passed; Development search shows the Published Event and hides it after Cancel | VERIFIED FOR LESSON SLICE | 26-Event multi-page browser scenario not executed |
| `FR-EVT-009`, `BR-EVT-006` | `EventsController.Cancel`, Manage POST form | `Cancel_RefusesIneligibleStateOrStart` ×4 (draft, cancelled, exact start, past start), `Lifecycle_ForeignOwnerCannotMutate(Cancel)` passed; Development Cancel → 302, row kept as Cancelled | VERIFIED FOR LESSON SLICE | |
| `FR-EVT-010`, `FR-SRH-008`, `BR-EVT-007` | Details accepts Published/Cancelled; cancellation notice in `Details.cshtml` | Anonymous Details for Cancelled → 200 with "This Event has been cancelled"; Draft/missing Details still 404 (`Details_DraftOrMissing_ReturnsEventNotFoundWith404`); Publish of Cancelled refused | VERIFIED FOR LESSON SLICE | Cancelled is terminal |
| `FR-EVT-011`, `BR-EVT-008` | `Delete` confirmation GET; guarded `DeleteConfirmed` POST | `Delete_ConfirmationGetIsSafe_AndPostDeletesDraft`, `Delete_RefusesPublishedCancelledAndForeign` ×3 passed; Development: confirmation GET 200 with no write, GET `/Events/DeleteConfirmed/{id}` → 404, Cancelled Delete GET 404 and POST refused, Draft POST removed the row | PARTIAL | Zero-current-Registration check needs Lesson 7 Registrations. GET to the POST-only action returns 404 (conventional routing), as the lesson test asserts |
| `FR-EVT-004`, `FR-EVT-006`, `BR-EVT-009–010` | Draft/Published Edit GET/POST; Cancelled refusal | `Edit_Published_ValidAndInvalidChanges`, `Edit_CancelledIsRefused`, updated `Edit_ForeignOrIneligibleEvent_DoesNotMutate` ×2 passed; Development Cancelled Edit GET → 302 with refusal message | PARTIAL | Published capacity floor needs Registration counts |
| `FR-EVT-005`, `FR-ACC-006`, `BR-AUT-001–002`, `BR-AUT-004` | Owned Manage and per-action role/ownership queries | `LifecyclePosts_RequireRoleAndAntiforgery` ×4 (anonymous → Login, Participant → AccessDenied), foreign-owner tests → 404 | PARTIAL | Participant/Administrator endpoints come in later lessons |
| `NFR-SEC-001`, `NFR-SEC-003` | Role and owner guards; POST antiforgery | Tokenless Organizer POST → 400 in tests (all 4 commands) and in Development (Publish) | VERIFIED FOR LESSON SLICE | |
| `NFR-USA-003–004`, `NFR-ACC-001–003` | Confirmation View; `TempData` status/error messages; `site.css` | Success message renders once after redirect and is gone on the next load; refusal messages rendered with `role="alert"` | IMPLEMENTED—UNVERIFIED | Keyboard focus, narrow viewport and screen-reader checks pending in a browser |
| `NFR-REL-001–002`, `AC-003`, `AC-005`, `AC-009–010` | Guarded mutations, cumulative suite | 56/56 passed; every refusal test compares full before/after row snapshots | PARTIAL | Registration/capacity coverage comes in Lesson 7; concurrent lifecycle races are Lesson 9 |

Development cleanup: disposable Events `L6Pub` (cancelled, Id 7), `L6Del` (Id 8) and `L6Msg` were removed; Development holds the 5 seeded Events.

Not yet executed: browser accessibility/responsive checks; second-Organizer manual ownership probes in Development (covered by the automated foreign-owner tests); the 26-Event pagination browser scenario.
