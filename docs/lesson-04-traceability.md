# CEMS Lesson 4 — Working Traceability Evidence

Date: 2026-11-24
Branch / commit: lesson-04 / see `git log` (commit "Lesson 04: Implemented and Verified")
Application / test target: net10.0
Database environment: Development on local SQL Server Express (`.\SQLEXPRESS`); tests on per-test GUID-named databases on the same instance via `CEMS_TEST_SQLSERVER` (LocalDB is not installed)
Automated results: 25 discovered / 25 executed / 25 passed / 0 failed / 0 skipped (8 authentication HTTP tests + 17 catalog cases); 0 fixture databases left behind
Manual observations: HTTP-level checks with curl (cookie jar + antiforgery tokens) against `dotnet run` in Development; browser checks pending

| SRS reference | Implementation | Check | Result |
| --- | --- | --- | --- |
| UC-002, FR-ACC-001–002 | Register action and Identity store | `DuplicateRegistration_IsRejectedWithoutCreatingSecondAccount` passed; Development register → 302 `/Events` with confirmation, user still anonymous | PASS |
| FR-ACC-003–004 | Login and SignInManager | `UnknownEmail_AndWrongPassword_ShowSameGenericLoginError` and `AuthenticatedParticipant_WithIdentityCookie_CanAccessParticipantPage` passed | PASS |
| FR-ACC-005, NFR-SEC-003 | Logout POST | `Logout_RejectsMissingToken_ThenEndsSignedInSession` passed (tokenless 400, session kept; with token, session ends) | PASS |
| FR-ACC-006, BR-AUT-001, BR-AUT-004 | Protected endpoints | `Anonymous_ParticipantRequest_RedirectsToLoginWithLocalReturnUrl`, `AuthenticatedParticipant_RoleProtectedProbe_IsDenied` (403), `OrganizerRole_AllowsTestOnlyProtectedEndpoint` passed | PASS |
| FR-ACC-007 | Local return URL processing | `ExternalReturnUrl_FallsBackToLocalEventsPage` passed; Development `ReturnUrl=/Participant` → 302 `/Participant` | PASS |
| NFR-SEC-001–002 | Identity configuration and roles | Migration review; seeded Organizer/Administrator roles present | PASS |
| NFR-SEC-004–005 | Secrets and safe error responses | Seed credentials and connection string only in user secrets; no secrets in tracked files | PASS |
| AC-002, AC-010 | Account and regression suites | Whole suite 25/25; Development catalog, Details 200/404, pageSize 400 retained signed out and signed in | PASS (automated); browser checks pending |

Migration upgrade: before and after applying `AddIdentityAuthentication` to the populated Development database, `seed-organizer-001` and all of its `Events.OrganizerId` references, the row counts, both Event check constraints, and both Event foreign keys were unchanged. After the Lesson 1–3 realignment the Development database was dropped and recreated from both migrations; the fresh seed has 5 Events owned by `seed-organizer-001`, with the Organizer and Administrator roles assigned.

Not yet executed: the legacy-account email-conflict scenario in a disposable database, and the browser checks (focus, layout, narrow widths).
