# CEMS — Outage/Restore Runbook and Security Incident Playbook

Related: [Operations-SOP.md](Operations-SOP.md) (planned changes) · [Production-Readiness.md](Production-Readiness.md) (owners, RPO/RTO decision, rehearsal record).

Use this rule to pick a document. **Planned change → SOP. Known symptom (HTTP 500, lost SQL connection, migration mismatch, empty catalog) → Runbook. Suspected misuse or disclosure → Playbook.**

Treat restored databases, backups and log extracts as sensitive: they contain Identity accounts and participant–Event associations.

---

## Part A — Outage and restore runbook

### A1. First, non-destructive checks (minimum privilege)

1. **Is it CEMS or the platform?** Request `/Events` and `/Home/Privacy`. Privacy needs no database, so if Privacy works but Events returns the generic error, suspect the database.
2. **Which artifact is running?** Compare the deployed package digest with the approved SOP record.
3. **Correlate.** Take the *Reference* shown on the generic error page (W3C trace ID: the 32-hex segment between the first two dashes). Search the restricted application log for that trace ID.
   - The sink must include logging scopes (`Logging:Console:IncludeScopes=true` or a JSON formatter); otherwise the trace ID is not written.
   - The HTTP metadata log (`Microsoft.AspNetCore.HttpLogging.HttpLoggingMiddleware`) gives the method, path, status and duration. The exception log gives the fault class.
4. **Database identity and reachability.** With a read-only diagnostic identity, confirm the server name, database name and `SELECT DB_NAME(), @@SERVERNAME`. Never use the migration or `sa` credential for diagnosis.
5. **Schema compatibility.** Run `SELECT MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId`. The last row must equal the newest migration in the deployed artifact (today: `20261210191726_EnforceCategoryNameUniqueness`).

| Symptom | Likely cause | First action | Escalate to |
| --- | --- | --- | --- |
| Generic error on every DB page; Privacy is fine | SQL unreachable, credentials rotated, firewall | Check the host secret reference and the SQL network path | Infrastructure operator / DBA |
| Errors after a release only | Migration not applied, or applied to another database | Compare migration head with the artifact; do **not** run `database update` with the runtime identity | Deployment operator |
| All users signed out after a restart | Data Protection key ring is ephemeral or unreadable | Check the key-ring location and permissions | Host security owner |
| Spike of HTTP 429 | Abuse, or legitimate users behind one NAT | Inspect partitions; adjust the approved budget via configuration (`RateLimiting:AccountPost:*`), not by removing the limiter | Application maintainer |
| Catalog empty but no errors | Wrong database (empty) or a restore to the wrong point | Confirm database identity (step 4) before anything else | DBA |

### A2. Isolated restore sequence (DBA or host operator only)

1. Obtain authorization and the recovery point from the DBA. Record the backup identity and time.
2. Restore to a **separate** database name; never overwrite the live database as the first step.
3. Verify the restored copy:
   - `SELECT COUNT(*) FROM Events`, `Registrations`, `AspNetUsers`, `AspNetUserRoles`, `Categories`.
   - Every Registration references an existing user and Event, and every Event an existing Category.
   - No Event has more current Registrations than its Capacity.
   - The `__EFMigrationsHistory` head matches the deployed artifact.
4. Only then, and with approval, decide on a switch-over (repoint the connection) or a targeted data repair.
5. Drop temporary restore copies and dispose of backup copies according to the retention decision.

Rehearsal (Lesson 9, local, isolated): see [Production-Readiness.md → OPS-RECOVERY](Production-Readiness.md#ops-recovery--backup-restore-and-procedures).

### A3. RPO and RTO

The recovery point objective (RPO, the maximum tolerable data loss) and the recovery time objective (RTO, the target time to usable service) are **institutional decisions**. They are recorded as BLOCKED—POLICY UNDECIDED in Production-Readiness until the data owner and DBA choose them. CEMS-specific concern: losing recent `Registrations` rows changes remaining capacity and what participants believe they hold. After a restore, participants who registered after the recovery point need communication that the privacy/communications owner decides.

---

## Part B — Security incident playbook: compromised Administrator

**Trigger scenario:** An Administrator account grants **itself** Organizer membership (`OrganizerGrant` where the actor equals the target). After signing in again, it opens the roster of an Event it does not own (`ForeignRosterRead`).

This is not an authorization bypass. Lesson 8 lets an Administrator self-grant, and the dual-role read exception then applies. That is the documented limit of "independent roles" (see the Lesson 9 discussion). This playbook handles it as a governance incident.

| Phase | Action | Owner | Evidence / output |
| --- | --- | --- | --- |
| Detect | Alert or review on: a security event where `Action=OrganizerGrant` and `ActorId == TargetId`, followed by `ForeignRosterRead` by the same actor | Security/operations owner | Security-event records (UTC time, actor ID, target IDs, trace IDs). No roster contents are needed |
| Triage | Was the grant expected (a ticket, a known person)? Confirm with the account owner out-of-band | Security/identity owner | Decision log entry |
| Contain | Remove the Organizer role (and, if compromise is suspected, the Administrator role) using *another* Administrator. Invalidate sessions: update the user's security stamp; existing cookies are rejected at the next security-stamp check (Identity default interval: 30 minutes, which CEMS does not shorten). For immediate effect, lock the account and/or rotate the key ring. Rotate the password via the recovery path | Identity/security owner, with the application operator | The role changes themselves produce security events |
| Preserve | Export only the relevant security-event and HTTP-metadata records to restricted storage and record their hash. Do not copy the roster page | Security owner | Evidence custody note |
| Investigate | Which Events' rosters were read (target IDs), when, and from which sessions. Could the actor also have touched the SQL principal, deployment pipeline or role tables directly? | Security owner, DBA | Timeline |
| Credential/key decision | If host or SQL access is suspected: rotate the runtime SQL credential and consider rotating the Data Protection key ring (this signs out all users) | Host security owner / DBA | Change record |
| Escalate | Hand the list of affected Events/participants (IDs only) to the data/privacy owner. Notification duty and wording are **institutional policy**; the developer does not decide recipients or deadlines | Data/privacy owner | Escalation record |
| Recover | Restore intended role assignments. Confirm the account can no longer read foreign rosters (direct URL → 404). Monitor | Application operator | Verification note |
| Review | Post-incident review: would a self-grant prohibition, independent approval or external identity governance have prevented this? Record the decision; implementing one needs its own requirement | All | Lessons learned |

**Tabletop record (Lesson 9):** see [Production-Readiness.md → OPS-RECOVERY](Production-Readiness.md#ops-recovery--backup-restore-and-procedures). Contacts and notification duties remain BLOCKED—POLICY UNDECIDED.
