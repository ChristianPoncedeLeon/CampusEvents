# CEMS Lesson 3 — Working Traceability Evidence

Date: 2026-11-24
Environment: Windows 11, `net10.0`; tests on per-test GUID-named databases on `.\SQLEXPRESS` via `CEMS_TEST_SQLSERVER` (master); all fixture databases removed after the run (0 `CemsL02Test_*` databases remaining).
Automated results: 25 discovered / 25 passed / 0 failed / 0 skipped (whole suite). Lesson 3 contributes 14 direct-controller cases and 3 HTTP cases.

| Requirement / Reference | Implementation / Artifact | Verification / Evidence | Status | Notes |
| --- | --- | --- | --- | --- |
| UC-001 | Events Index and retained Details | HTTP catalog and Details checks | PARTIAL | Registration availability and Cancelled Details remain open |
| FR-SRH-001–002 | EventsController.Index | `Index_ReturnsPublishedUpcomingEventsInChronologicalOrder` passed | VERIFIED FOR LESSON SLICE | |
| FR-SRH-003 | Details action and View | `Details_DraftOrMissing_ReturnsEventNotFoundWith404` passed | VERIFIED FOR LESSON SLICE | |
| FR-SRH-004 / FR-SRH-008 | Details scope | — | PARTIAL | Availability and Cancelled direct-link behavior pending |
| FR-SRH-005–006 | Index predicates and GET form | `Index_SearchAndCategory_ReturnsOnlyMatchingPublicEvents` passed | VERIFIED FOR LESSON SLICE | |
| FR-SRH-007 | Index empty state | `Index_NoPublicMatches_NormalizesPageAndReturnsEmptyState` passed | VERIFIED FOR LESSON SLICE | |
| FR-SRH-009 | Count, bounds, and navigation | `Index_Pagination_UsesAllowedSizesAndStablePageBoundaries` (10/25/50) passed | VERIFIED FOR LESSON SLICE | Browser walk of First/Previous/Next/Last with the practice dataset still to be recorded |
| SRS §11 | Page normalization | `Index_PageNumber_NormalizesAgainstFilteredMatches` (4 cases) and HTTP `page=abc` passed | VERIFIED FOR LESSON SLICE | |
| pageSize contract | Strict 10/25/50 with HTML 400 | 3 controller cases + 2 HTTP cases passed; Development `/Events?pageSize=11` → 400 | VERIFIED FOR LESSON SLICE | |
| NFR-PER-002 | Database query | Filtering/count/paging composed before materialization | PARTIAL | No measured performance evidence |
| NFR-ACC-001–003 / NFR-COM-002 | Razor and site.css | — | PARTIAL | Keyboard and narrow-viewport observations pending |
| AC-001 / AC-010 | Catalog and automated checks | Suite above | PARTIAL | Lesson 4 refers to "six methods / ten cases"; Lesson 3 v3.1.0 authors seven methods / fourteen cases — the Lesson 3 suite was used |
