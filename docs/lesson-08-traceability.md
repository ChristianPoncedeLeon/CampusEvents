# CEMS Lesson 8 — Working Traceability Evidence

Date: 2026-12-10
Lesson document: Lesson 08 v2.4.0
Branch / commit: lesson-08 / see `git log` (commit "Lesson 08: Implemented and Verified")
Application / test target: net10.0
Database environment: Development on local SQL Server Express (`.\SQLEXPRESS`); tests on per-test GUID-named databases on the same instance via `CEMS_TEST_SQLSERVER` (LocalDB is not installed)
Test clock: `FakeTimeProvider` fixed at 2026-04-15 16:00:00Z in a custom UTC−04 zone (application-local 12:00:00)
Automated results: 90 discovered / 90 executed / 90 passed / 0 failed / 0 skipped (69 retained from Lessons 2–7 + 15 lesson-provided Lesson 8 cases + 6 authored Lesson 8 cases); 0 fixture databases left behind
Build: 0 errors; the 4 existing NuGet advisory warnings (NU1902) for Identity packages 10.0.13 remain
Migration: `20261210191726_EnforceCategoryNameUniqueness` inspected and applied to Development. It sets `Categories.Name` to `nvarchar(100)` with collation `SQL_Latin1_General_CP1_CI_AS` and adds the unique index `IX_Categories_Name`. `Down()` reverses both. `FK_Events_Categories_CategoryId` is unchanged (Restrict, which SQL Server shows as NO_ACTION). All 5 Events kept their Category references.
Manual observations: HTTP-level checks with curl against `dotnet run` in Development, signed in as the seeded Administrator (`admin@campus.local`, Administrator only) and the seeded Organizer (`organizer@campus.local`, Organizer only). They used a disposable Category, a disposable Published Event and a temporary Organizer grant on the existing student account; all were removed or reverted afterwards. Browser checks are pending.

## Lesson 8 automated cases

Lesson-provided (15 executions):
- `OrganizerOversight_OwnerForeignAndDualRoleScopesAreEnforced`.
- `AdminRoutes_RequireAdministrator` ×4 (`/Admin`, `/Admin/Events`, `/AdminUsers`, `/AdminCategories`).
- `AdminCancel_FuturePublishedOtherOwnersEvent_RetainsOrganizerId`.
- `AdminCancel_MissingAntiforgeryTokenIsRejected`.
- `AdminCancel_RejectsInvalidStateAndTime` ×4 (draft, cancelled, at-start, past-start).
- `OrganizerRole_GrantAndRemoveChangeMembershipOnly`.
- `Categories_CaseVariantNamesConflict`.
- `CategoryDatabase_UniqueIndexRejectsCaseVariants`.
- `CategoryDelete_ReferencedRefusedAndUnusedSucceeds`.

Authored here (6 executions). The lesson names these checks but provides no source.
- `RegistrationLinks_ReflectIndependentRolesAndOwnerScope`:
  - An Organizer-only owner sees links for their Draft, Published and Cancelled Events. A foreign Event returns 404 and the page contains no participant email.
  - An Administrator-only account sees Event oversight with no "View Registrations" links, and the direct route redirects to AccessDenied.
  - A dual-role account sees one link per card, and each link returns 200.
- `AdminEvents_EmptyAndFirstPageBoundaries_AreExplicit` ×4 (0, 1, 10 and 11 Events):
  - 0 Events: the empty state is shown, with no result count and no pagination.
  - 1 and 10 Events: no pagination.
  - 11 Events: a Next link (`rel="next"`) and no Previous link.
- `AdminEvents_PaginatesAcrossAllOwnersAndStatuses_WithStablePageState`:
  - 57 Events across two owners and all three statuses, with identical start times, so ordering falls back to Id.
  - Default page size 10; `pageSize=25&page=3` shows Events 51–57; `page=999` is clamped to "Page 2 of 2"; negative and malformed `page` values return page 1; `pageSize` 7, `abc` and 0 return 400.
  - A cancel POST from page 2 of 25 redirects back with `page=2&pageSize=25`, sets the status to Cancelled and keeps the owner.

## Traceability

| Requirement / Reference | Implementation / Artifact | Verification / Evidence | Status | Notes |
| --- | --- | --- | --- | --- |
| `UC-006`, `FR-REG-009`, `FR-REG-010` | `EventsController.Registrations` (Organizer role, then owner OR Administrator predicate), `OrganizerRegistrationViewModel`, read-only `Registrations.cshtml`, "View Registrations" link on Manage | `OrganizerOversight_OwnerForeignAndDualRoleScopesAreEnforced` and `RegistrationLinks_ReflectIndependentRolesAndOwnerScope` passed. Development: Organizer `/Events/Registrations/1` → 200 ("Current registrations 0"); missing Event 99999 → 404; Manage lists links for all 5 owned Events; Administrator-only → AccessDenied | VERIFIED FOR LESSON SLICE | No Development Registrations existed, so the participant list was checked only by the HTTP tests |
| `FR-ADM-001`, `BR-AUT-003`, `BR-AUT-004` | `[Authorize(Roles = Administrator)]` on `AdminController`, `AdminUsersController` and `AdminCategoriesController`; Administration nav link only for Administrators | `AdminRoutes_RequireAdministrator` ×4 passed. Development: Organizer → AccessDenied for `/Admin`, `/AdminUsers` and `/AdminCategories`; anonymous `/Admin` → Login with local ReturnUrl; nav link present for the Administrator and absent for the Organizer; dashboard shows the Event Oversight, Organizer Access and Categories cards | VERIFIED FOR LESSON SLICE | |
| `FR-ADM-002`, `UC-007` | `AdminUsersController.GrantOrganizer` / `RemoveOrganizer` (anti-forgery POST, membership change only) | `OrganizerRole_GrantAndRemoveChangeMembershipOnly` passed: a fresh session gains, then loses, Manage access; DisplayName, Email, Event ownership and the acting Administrator's role are unchanged. Development: grant on the student → 302 with 1 Organizer membership; remove → 0 memberships | VERIFIED FOR LESSON SLICE | |
| `FR-ADM-003`, `UC-008`, `FR-SRH-009` | `AdminController.Events` (all owners and statuses, page sizes 10/25/50, page clamping), `AdminEventsViewModel`, `Admin/Events.cshtml` | Both authored pagination tests passed. Development: "Showing 1–5 of 5 Events." / "Page 1 of 1"; `pageSize=7` → 400; `page=99&pageSize=25` → "Page 1 of 1"; no "View Registrations" links for the Administrator-only account | VERIFIED FOR LESSON SLICE | |
| `FR-ADM-004`, `FR-EVT-010`, `UC-008` | `AdminController.CancelEvent` (Published and before start, using `TimeProvider`; `OrganizerId` kept; page state kept) | `AdminCancel_FuturePublishedOtherOwnersEvent_RetainsOrganizerId`, `AdminCancel_MissingAntiforgeryTokenIsRejected` and `AdminCancel_RejectsInvalidStateAndTime` ×4 passed. Development, on a disposable Published Event owned by the seed Organizer: cancel from `pageSize=25` → 302 to `?page=1&pageSize=25`; row status Cancelled with owner still `seed-organizer-001`; "… was cancelled by an Administrator." shown; second cancel → "Only a Published Event can be cancelled."; tokenless POST → 400 | VERIFIED FOR LESSON SLICE | Joining Administrator cancellation to the Registration lock protocol is Lesson 9 scope |
| `FR-ADM-005`, `FR-ADM-006`, `BR-CAT-001`, `BR-CAT-002` | `AdminCategoriesController` (Create/Edit/Delete; uniqueness pre-check plus handling of the unique-index violation; refusal when Events still reference the Category), `CategoryInputModel`, `CategoryDeleteViewModel`, collation and unique-index migration | `Categories_CaseVariantNamesConflict`, `CategoryDatabase_UniqueIndexRejectsCaseVariants` (SQL error 2601/2627 names `IX_Categories_Name`) and `CategoryDelete_ReferencedRefusedAndUnusedSucceeds` passed. Development: create "Smoke L8 Category" → 302; "smoke l8 CATEGORY" → 200 with a form error, still 1 row; renaming to "academic" → 200 with a form error; deleting Academic (referenced) → "This Category is in use and cannot be deleted.", row kept; deleting the unused smoke Category → removed | VERIFIED FOR LESSON SLICE | |
| `FR-ACC-006`, `AC-006`, `AC-007` | Participant and Organizer protections retained; Administrator operations added | All 69 earlier tests still pass, plus the role matrix above (Organizer-only, Administrator-only, dual-role, anonymous) | PARTIAL | Browser keyboard, focus and responsive checks pending |
| `AC-010` | Cumulative suite | 90/90 passed | PARTIAL | |

Development cleanup:
- The disposable Event "Smoke L8 Event" (Id 12) and the disposable Category "Smoke L8 Category" (Id 4) were deleted.
- The student account's temporary Organizer grant was removed.
- Development holds 5 Events, 3 Categories, 3 users, 2 role memberships and 0 Registrations, the same as before the session.

Not yet executed: browser accessibility and responsive checks for the Administration pages.
