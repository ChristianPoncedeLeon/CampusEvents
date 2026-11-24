# CEMS — Working Traceability Record (Lessons 1–2)

Date of observations: 2026-11-24
Environment: Windows 11, .NET 10 SDK, `net10.0`; Development database on local SQL Server Express (`.\SQLEXPRESS`, Windows authentication). LocalDB is not installed, so automated tests use the lesson-documented `CEMS_TEST_SQLSERVER` override pointing at `master` on the same instance.
Note: the repository was realigned to the Lesson 1 v4.3.11 / Lesson 2 v4.2.0 baseline (solution layout, test project, Bootstrap removal, `TimeProvider`-based seeding) on branch `lesson-04`.

## Lesson 1

| Requirement / Reference | Implementation / Artifact | Verification / Evidence | Status | Notes |
| --- | --- | --- | --- | --- |
| SRS §3.1–3.2 | `CampusEvents.slnx`, `src/CampusEvents`, `tests/CampusEvents.Tests`, project-owned `site.css`, Git repository | `dotnet build`: 0 errors, 0 warnings; `dotnet test`: 25/25 passed | PARTIAL | The Lesson 1 temporary-title test was retired by Lesson 2 as instructed |
| SRS §9.2 | `GET /Events` → controller → Razor → HTML | `GET /` and `GET /Events` returned 200 HTML; `/css/site.css` 200; no Bootstrap references | VERIFIED FOR LESSON SLICE | Browser keyboard/narrow-width checks still to be recorded by the student |

## Lesson 2

| Requirement / Reference | Implementation / Artifact | Verification / Evidence | Status | Notes |
| --- | --- | --- | --- | --- |
| UC-001 | `EventsController.Index`, `Details`; Events Razor Views | HTTP checks: catalog and Details | PARTIAL | Search/filter/pagination added in Lesson 3; registration availability pending |
| FR-SRH-001 / BR-EVT-005 | `EventsController.Index` | `Index_ReturnsPublishedUpcomingEventsInChronologicalOrder` passed; fresh seed shows Library Research Night, Career Networking Lunch | VERIFIED FOR LESSON SLICE | |
| FR-SRH-002 | `EventsController.Index` ordering | Ordering assertions passed (incl. equal-start tie-breaks in pagination test) | VERIFIED FOR LESSON SLICE | |
| FR-SRH-003 | `EventsController.Details`; `Details.cshtml`; `EventNotFound.cshtml` | `Details_DraftOrMissing_ReturnsEventNotFoundWith404` passed; `/Events/Details/1` 200, Draft ID 3 → 404 | VERIFIED FOR LESSON SLICE | |
| FR-SRH-004 | `Details.cshtml` | Status, Category, schedule, Organizer, "60 places" rendered | PARTIAL | Current availability requires Registration data |
| FR-SRH-008 | Published-only Details query | — | DEFERRED | Cancelled direct-link visibility not implemented |
| BR-EVT-001 / 003 / 004 | `ApplicationDbContext`; `InitialCemsCatalog` | Check constraints and FKs present in applied schema | IMPLEMENTED—UNVERIFIED | Optional invalid-write test not authored |
| BR-CAT-001 | Category mapping | — | DEFERRED | Case-insensitive uniqueness not implemented |
| BR-CAT-002 | Restricted delete | Migration FK inspection | IMPLEMENTED—UNVERIFIED | |
| NFR-SEC-004–005 / NFR-ACC-002–003 / NFR-COM-002 | User secrets; 404 handling; semantic Views; `site.css` | Secrets only in user-secrets; 404 page without diagnostics | PARTIAL | Keyboard/viewport observations pending |
| NFR-PER-001–002 | Composed query | Filtering in SQL (EF command log) | PARTIAL | |
| AC-001 / 005 / 008–011 / 013 | Models, migrations, tests, setup | Fresh drop/update/seed: 5 Events, 3 Categories, 1 organizer | PARTIAL | `DevelopmentSeedTests` from the "revised test project" is referenced by Lesson 2 but its code is not in the lesson — NOT EXECUTED |
