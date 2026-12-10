# CEMS — Deployment Standard Operating Procedure (SOP)

Scope: planned, approved promotion of a CEMS Release artifact and its reviewed EF Core migrations to an approved host. Lesson 10 supplies the host-specific commands (Azure for Students). This SOP is the go/no-go and verification frame that wraps them. Never put secret values into this document, the change record, a terminal screenshot or a commit.

Related: [Production-Readiness.md](Production-Readiness.md) (controls, owners, decisions) · [Recovery-and-Incident-Response.md](Recovery-and-Incident-Response.md) (outage, restore, incident) · [Project1-Traceability.md](Project1-Traceability.md) (SRS evidence).

## Roles

| Role | Responsibility in this SOP |
| --- | --- |
| Change owner (application maintainer) | Requests the change, supplies the commit, artifact digest, test evidence and migration list |
| Reviewer | Independently checks the evidence and approves or rejects the change |
| Deployment operator | Holds the migration (deployment) SQL principal; applies migrations; promotes the artifact |
| DBA / backup operator | Confirms the recovery point and restore access before the change |
| Data/privacy owner | Consulted only when the change alters participant-data handling |

For the course, one student may hold several roles. Record each role separately in the change record anyway.

## Stages

| Stage | Operator action | Required handoff information | Stop condition |
| --- | --- | --- | --- |
| 1. Approve | Confirm the change owner, reviewer, target environment and deployment window. Confirm the CI run for the exact commit passed. | Approval, source commit, CI run URL, artifact name, Release ZIP SHA-256 from the CI step summary | No approval, CI failed or not run for this commit, or digest missing |
| 2. Preflight | Recompute the artifact SHA-256 and compare it to the approved digest. Confirm the target SQL database identity (server and database name), the current `__EFMigrationsHistory` head, the protected configuration references, the runtime vs migration principals, and a recent recovery point with its owner. | Configuration and privilege references (names, not values), migration head before the change, backup or point-in-time reference, recovery owner | Digest mismatch, unknown target database, missing backup decision, the runtime credential being used for migration |
| 3. Change | Apply the reviewed migrations with the deployment principal (scripted or bundle; never `EnsureCreated`, never drop and recreate), then promote the approved artifact and start CEMS with `ASPNETCORE_ENVIRONMENT=Production`. | Ordered steps executed, timestamps, migration head after the change, change-record ID | Migration error: stop and go to Respond. Do not "retry until it works" |
| 4. Verify | Startup log clean. Public catalog (search, Category, 10/25/50 paging). Participant register/cancel. Organizer create/publish and own roster. Administrator oversight, cancel, roles and Categories. Role denials by direct URL. A generic error page with no technical detail. Data persists after a refresh. TLS, cookie (`Secure`, `HttpOnly`) and HSTS checks. | Smoke-test outcomes with correlation (trace) IDs, schema version, browser and date | Any core workflow fails, or data does not persist |
| 5. Respond | If promotion or verification fails, decide: roll back the binary (only if the schema is still compatible), redeploy, restore (see the runbook) or escalate. Preserve the logs and the change record. | Trigger, decision, responsible operator, preserved evidence, communications owner | — |

## Go/no-go checklist (stage 1–2)

- [ ] Commit and CI run identified. All tests passed in CI. The TRX artifact is retained.
- [ ] Release ZIP SHA-256 recomputed locally and equal to the CI step summary.
- [ ] Migration list reviewed (`dotnet ef migrations list`; a generated script was inspected).
- [ ] The runtime and migration SQL principals are distinct (OPS-PRIV). The migration credential is not in the app's settings.
- [ ] `ConnectionStrings:DefaultConnection` is supplied by the host secret store. No `SeedAccounts:*` exists in production.
- [ ] The Data Protection key-ring location is persistent and protected (OPS-SECRETS).
- [ ] A recent recovery point exists, and the restore owner is reachable (OPS-RECOVERY).
- [ ] A rollback trigger and decision owner are named.

## Rollback decision

A binary rollback restores code, not rows. It is safe only when the previous artifact is compatible with the current schema. The migrations to date (`InitialCemsCatalog` … `EnforceCategoryNameUniqueness`) are additive or constraint-tightening. A rollback past a migration that added a unique index needs the DBA, not a redeploy. When in doubt: stop, keep the failed state for diagnosis, and follow the runbook.

## Release evidence (Lesson 9 handoff)

| Item | Value |
| --- | --- |
| Local Release artifact | `artifacts/CampusEvents-Release.tar` (generated, not committed), 83,912,192 bytes, SHA-256 `d89fff7550bcc70487a1df4ba3b2b3f97a576bcbbe9bc01c0f4df27351f021d3`, built 2026-12-10 from the code in commit "Lesson 09: Implemented and Verified". Details: [Production-Readiness.md](Production-Readiness.md#ops-supply--dependency-advisories-and-release-provenance) |
| CI Release artifact | `cems-release-0d64e549d30d6e3c47e2eaac71b831672e49c3a1` / `cems-release.zip`, SHA-256 `097CA203681C26F658A61F6C76862F0BF16DA942FF842080ECD4A65F99CB8D70`, from [CEMS CI run 48640031427](https://github.com/ChristianPoncedeLeon/CampusEvents/actions/runs/48640031427) (PR #1, head `ef4e174`, tests 109/109). The artifact expires 2026-12-24, so re-run CI or promote before then. This is the artifact to approve in SOP stage 1 for Lesson 10 |
| Target host, URL, migration head after deployment, smoke results | PENDING — LESSON 10 |
