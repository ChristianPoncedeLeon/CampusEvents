# CEMS Lesson 5 — Working Traceability Evidence

Date: 2026-12-10
Lesson document: Lesson 05 v3.2.0 (revision 2026.11.09.1)
Branch / commit: lesson-05 / see `git log` (commit "Lesson 05: Implemented and Verified")
Application / test target: net10.0
Database environment: Development on local SQL Server Express (`.\SQLEXPRESS`); tests on per-test GUID-named databases on the same instance via `CEMS_TEST_SQLSERVER` (LocalDB is not installed)
Automated results: 36 discovered / 36 executed / 36 passed / 0 failed / 0 skipped (17 catalog cases + 8 authentication HTTP tests + 11 new Organizer cases R1–R5); 0 fixture databases left behind
Build: 0 errors; 4 NuGet advisory warnings (NU1902, GHSA-47j5-f64q-w7xc) for `Microsoft.AspNetCore.Identity.EntityFrameworkCore` / `Microsoft.Extensions.Identity.Core` 10.0.13 — package advisory, not a code warning
Manual observations: HTTP-level checks with curl (cookie jar + antiforgery tokens) against `dotnet run` in Development, signed in as the seeded Organizer; browser checks pending

| Requirement / Reference | Implementation / Artifact | Verification / Evidence | Status | Notes |
| --- | --- | --- | --- | --- |
| `UC-005`, `FR-EVT-001–003` | `EventsController.Create`, `EventInputModel`, `Create.cshtml` | `Create_ValidPost_ForcesAuthenticatedOwnerAndDraft` passed (forged `OrganizerId`/`Status`/`CreatedAt` ignored); Development valid Create → 302 `/Events/Manage`, row persisted with Status Draft, owner `organizer@campus.local`, server `CreatedAt` | PARTIAL | Draft creation and server-assigned ownership implemented; lifecycle parts of UC-005 come in Lesson 6 |
| `FR-EVT-005`, `BR-AUT-002` | `Manage`, `Manage.cshtml` | `Manage_RealRoleAndOwnerScoping_IsEnforced` passed (anonymous → Login, Participant → AccessDenied, foreign Event hidden); Development Manage lists 5 owned Events, Edit link only on the Draft | VERIFIED FOR LESSON SLICE | |
| `FR-EVT-004`, `BR-EVT-001`, `BR-EVT-003–004` | `EventInputModel`, `ValidateCategoryAsync`, Create/Edit POST | `Create_InvalidInput_RedisplaysFormWithoutWrite` ×5 passed (required, whitespace, chronology, capacity 0, unknown Category); Development chronology and Category 9999 rejections, no row inserted | PARTIAL | Field, time, capacity, and Category validation for Draft Create/Edit |
| `FR-EVT-006`, `BR-AUT-004` | Edit GET/POST with ownership + Draft predicates | `Edit_ForeignOrIneligibleEvent_DoesNotMutate` ×3 and `Edit_OwnedDraft_ValidAndInvalidPosts_PreserveBoundaries` passed; Development Edit GET Published/Cancelled → 404, POST Published → 404 with row unchanged, valid owned-Draft edit → 302 with Status still Draft | PARTIAL | Wider FR-EVT-006 lifecycle scope remains tracked |
| `NFR-SEC-003`, `NFR-REL-001–002` | Antiforgery, guarded assignments and save | Development tokenless Create POST → 400; invalid Create/Edit left rows unchanged; valid writes persisted across requests | PASS (HTTP) | Continuing obligations |
| `NFR-USA-002`, `NFR-ACC-001–003`, `NFR-COM-002` | Organizer Razor views and `site.css` | Retained input + field errors asserted in tests | IMPLEMENTED—UNVERIFIED | Keyboard focus and narrow-viewport checks pending in a browser |
| `FR-SRH-009`, `FR-ACC-001–007`, `AC-010` | Inherited catalog, Identity and cumulative test suite | All 25 inherited tests passed; Development `/Events` 200 without the new Draft; anonymous nav has no Organizer Events link | PASS | Retained catalog and account contracts |

Development cleanup: the smoke-test Event (`L5Smoke`, Id 6) was deleted after verification; Development holds the 5 seeded Events.

Not yet executed: browser checks (keyboard focus, narrow-width layout, visual validation feedback); foreign-owner manual scenario in Development (seed has a single Organizer — covered by the automated R1/R4 tests instead).
