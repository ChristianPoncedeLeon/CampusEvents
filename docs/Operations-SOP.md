# CEMS — Deployment Standard Operating Procedure (SOP)

Scope: planned, approved promotion of a CEMS Release artifact and its reviewed EF Core migrations to an approved host. Lesson 10 supplies the host-specific commands (Azure for Students). This SOP is the go/no-go and verification frame that wraps them. Never put secret values into this document, the change record, a terminal screenshot or a commit.

Related: [Production-Readiness.md](Production-Readiness.md) (controls, owners, decisions) · [Recovery-and-Incident-Response.md](Recovery-and-Incident-Response.md) (outage, restore, incident) · [RTM.md](../RTM.md) (SRS evidence).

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
| Target host, URL, migration head after deployment, smoke results | See "Lesson 10 deployment evidence" below |

## Azure for Students procedure (Lesson 10)

This section is the host-specific part of stages 2–4 for the approved environment. Paths executed: **manual** (first release) and **hybrid** (every later release, through GitHub Actions). The fully automated IaC path and the AI-agent path were not selected.

Rules for every step:
- Confirm the **subscription name is "Azure for Students"** (not "Starter") on every create wizard.
- Confirm the final **Review + create** summary says **Free F1** (Web App) and **Free offer** (SQL).
- Stop if any charge appears.
- Never show connection strings, passwords or subscription IDs on screen while recording.

### Decisions and inventory (fill in names, never secret values)

| Item | Decision / value |
| --- | --- |
| Subscription | Azure for Students (full offer). Status: PENDING ENROLLMENT |
| Region (Web App and SQL in the same region) | PENDING |
| Budget alerts | $5 and $10 (warnings only, not a cap) |
| Resource group | `rg-cems-<alias>` — PENDING |
| SQL logical server / database | `<sql-server>.database.windows.net` / `cemsdb`, General Purpose serverless **free offer**, auto-pause when the free allowance is exhausted |
| SQL principals | SQL administrator (bootstrap and migrations only; never in app settings) · `cems_runtime` contained user (`db_datareader` + `db_datawriter` only) |
| Web App / plan | `cems-<alias>-<suffix>`, **Windows**, runtime stack **.NET 10 (LTS)** (CEMS targets `net10.0`, so .NET 11 is not used), plan **Free F1**, HTTPS Only on |
| Application time zone (OPS-TIME) | `WEBSITE_TIME_ZONE = SA Western Standard Time` (Atlantic Standard Time, UTC−04, no DST: Puerto Rico) |
| Data Protection key ring | App Service (Windows) persists it automatically under `%HOME%\ASP.NET\DataProtection-Keys`, shared storage that survives restarts and redeploys. Verify a login survives a restart (stage 4) |
| Production Administrator | Created with the `bootstrap-administrator` command (below); never with Development `SeedAccounts:*` |

### Step A — Resource group and free Azure SQL database (portal)

1. **Resource groups → Create**: the subscription, `rg-cems-<alias>`, the approved region.
2. **SQL databases → Create**:
   - database `cemsdb` in that resource group; **Server → Create new** with a globally unique name, the same region and **SQL authentication**;
   - an admin login that is not `sa`, with a strong private password;
   - **Compute + storage**: apply the **Free offer** (General Purpose serverless, 100,000 vCore-seconds / 32 GB) and choose **Auto-pause the database until next month**. If no free offer is shown, **stop**;
   - **Networking**: Public endpoint, **Selected networks**, **Add current client IPv4**. Leave "Allow Azure services…" **off**;
   - **Additional settings**: blank database (no sample).
3. Record the server FQDN and the free-offer choice in the inventory above.

### Step B — Reviewed schema (migration operator)

1. Generate the reviewed script from the release commit:
   ```powershell
   dotnet tool restore
   dotnet ef migrations script --idempotent --project .\src\CampusEvents\CampusEvents.csproj `
       --startup-project .\src\CampusEvents\CampusEvents.csproj -o .\artifacts\cems-idempotent.sql
   ```
2. Review it. Expect:
   - four migrations: `InitialCemsCatalog` … `EnforceCategoryNameUniqueness`;
   - 11 tables: `Categories`, `Events`, `Registrations`, seven `AspNet*` and `__EFMigrationsHistory`, with their indexes and foreign keys;
   - no `DROP TABLE` and no seed `INSERT`s.

   The only `DROP` is EF's default-constraint removal before `ALTER COLUMN [Categories].[Name]`.
3. Apply it **as the SQL administrator** to `cemsdb` with `sqlcmd`. The script uses `GO` batch separators, so don't paste it into the portal Query editor. Two `sqlcmd` flags matter:
   - **`-I` is mandatory.** It turns on `QUOTED_IDENTIFIER`. Without it, the filtered unique indexes fail and the run stops after the first migration (observed in the rehearsal below).
   - `-b` stops on the first error.

   `sqlcmd` prompts for the password because `-P` is omitted:
   ```powershell
   sqlcmd -S tcp:<sql-server>.database.windows.net,1433 -d cemsdb -U <sql-admin> -N -b -I -i .\artifacts\cems-idempotent.sql
   ```
   Re-running is safe: applied migrations are skipped. The `Warning! The maximum key length for a clustered index is 900 bytes` lines are the standard Identity schema warnings, not errors.
4. Alternative: `dotnet ef database update` with the administrator connection supplied **only** through a temporary environment variable in the same PowerShell session:
   ```powershell
   $env:ConnectionStrings__DefaultConnection = Read-Host 'Admin connection (not echoed to history)'
   dotnet ef database update --project .\src\CampusEvents\CampusEvents.csproj
   Remove-Item Env:ConnectionStrings__DefaultConnection
   ```
5. Never run tests against this database. Never put the admin connection in App Service or GitHub.

### Step C — Runtime identity (SQL administrator)

1. In the Query editor on `cemsdb`, run [deploy/sql/01-create-runtime-user.sql](../deploy/sql/01-create-runtime-user.sql) after replacing the password placeholder in the editor only. Do not save the file with the password.
2. Run [deploy/sql/02-verify-runtime-user.sql](../deploy/sql/02-verify-runtime-user.sql) and record the evidence:
   - roles are exactly `db_datareader` and `db_datawriter`;
   - the four DML checks are `1`;
   - `can_create_table`, `can_alter_schema`, `can_manage_users` and `is_db_owner` are `0`;
   - the newest migration is `20261210191726_EnforceCategoryNameUniqueness`.

### Step D — Web App on Free F1 (portal)

1. **App Services → Create → Web App** with these settings:
   - Publish **Code**, runtime stack **.NET 10 (LTS)**, OS **Windows**, the same region;
   - **App Service plan → Create new → Free F1**;
   - Application Insights **off**.
2. Check that **Review + create** shows Free F1, then create.
3. **Settings → Configuration → General settings**: **HTTPS Only = On**, minimum TLS 1.2, FTP state **Disabled**.
4. **Settings → Environment variables → App settings**: add the three settings below, then **Apply**. The app restarts.

| Name | Value |
| --- | --- |
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `ConnectionStrings__DefaultConnection` | `Server=tcp:<sql-server>.database.windows.net,1433;Initial Catalog=cemsdb;User ID=cems_runtime;Password=<runtime-password>;Encrypt=True;TrustServerCertificate=False;Connection Timeout=60;` (entered privately) |
| `WEBSITE_TIME_ZONE` | `SA Western Standard Time` |

   Do **not** add `SeedAccounts:*`, `AdministratorBootstrap:*` or the SQL administrator credential. Connection Timeout is 60 s because the free database can be auto-paused, and resuming takes time.
5. **Properties → Outbound IP addresses**: on the SQL server go to **Networking → Firewall rules** and add one rule per address (`webapp-out-1`, …). Re-check after any plan or region change.

### Step E — Production Administrator bootstrap (operator, once)

The application has no HTTP endpoint that creates Administrators. The operator runs the published app once as a command from their own machine. It uses the **runtime** user, which needs only data read/write, through the temporary client-IP firewall rule from Step A. Values come from session environment variables, never from command arguments:

```powershell
dotnet publish .\src\CampusEvents\CampusEvents.csproj -c Release -o .\artifacts\Cems-Release
$env:ASPNETCORE_ENVIRONMENT = 'Production'
$env:ConnectionStrings__DefaultConnection = Read-Host 'Runtime connection'
$env:AdministratorBootstrap__Email = '<admin email>'
$env:AdministratorBootstrap__Password = Read-Host 'New Administrator password'
dotnet .\artifacts\Cems-Release\CampusEvents.dll bootstrap-administrator; "exit code: $LASTEXITCODE"
Remove-Item Env:ConnectionStrings__DefaultConnection, Env:AdministratorBootstrap__Email, Env:AdministratorBootstrap__Password
```

**What the command does:**
- It creates any missing `Administrator` and `Organizer` roles, plus the Administrator account (or promotes an existing account without changing its password), in **one transaction**.
- It logs only the user id and the outcome (`Created`, `PromotedExisting` or `AlreadyAdministrator`).

**Exit codes:**
- `0` = success;
- `1` = Identity refused, for example a weak password; nothing was written;
- `2` = setting missing; nothing was written.

The password must meet the app policy: at least 8 characters, with an upper-case letter, a lower-case letter and a digit.

After the bootstrap, **remove the temporary client-IP firewall rule** unless more operator work follows.

### Step F — Manual release (first deployment)

Use the **CI-built** ZIP for the approved commit:
1. Download it: `gh run download <run-id> -n cems-release-<sha>`.
2. Recompute the hash and compare it with the `.sha256` file and the step summary:
   ```powershell
   (Get-FileHash .\cems-release.zip -Algorithm SHA256).Hash
   ```
3. Deploy:
   ```powershell
   winget install --exact --id Microsoft.AzureCLI    # once
   az login
   az account set --subscription "Azure for Students"
   az account show --output table
   az webapp deploy --resource-group rg-cems-<alias> --name <web-app> --src-path .\cems-release.zip --type zip
   ```
4. Open `https://<web-app>.azurewebsites.net/Events`. On HTTP 500, check the following in order: firewall (outbound IPs), app settings names, schema present, runtime user. Do not redeploy blindly.

### Step G — Hybrid release (GitHub Actions, every later release)

1. **Web App → Deployment Center**:
   - Source **GitHub**, this repository, branch `main`, build provider **GitHub Actions**;
   - Authentication **User-assigned identity (OpenID Connect)**, not a publish profile;
   - Save.
2. Azure commits its own generated workflow to `main`. That workflow deploys **without** the CEMS tests: **delete it** in a follow-up commit, keeping only `cems-ci.yml` and `cems-deploy-azure.yml`.
3. **GitHub → Settings → Secrets and variables → Actions**: confirm the secrets `AZURE_CLIENT_ID`, `AZURE_TENANT_ID` and `AZURE_SUBSCRIPTION_ID`. There is **no** client secret and **no** publish profile. Then add the variable `AZURE_WEBAPP_NAME` = the Web App name.
4. Confirm the Azure federated credential trusts this repository's `main` branch with the subject format GitHub actually issues, and that its role is scoped to the Web App only.
5. **Settings → Rules → Rulesets**: require the **CEMS CI / build-test-publish** check before merging to `main`.
6. Release:
   - merge a PR to `main`. **CEMS Azure Deploy** runs CI first; only if CI passes does it download that run's ZIP, verify its SHA-256, log in with OIDC, deploy and smoke-test `/Events`;
   - record the run URL, commit, digest and URL below.

### Lesson 10 deployment evidence

| Item | Value |
| --- | --- |
| Live URL | PENDING |
| Manual release: commit, ZIP SHA-256, `az webapp deploy` result | PENDING |
| Hybrid release: CEMS Azure Deploy run URL, deployed commit, digest, smoke test | PENDING |
| Schema head after deployment | PENDING (expected `20261210191726_EnforceCategoryNameUniqueness`) |
| Runtime-user permission evidence (Step C) | PENDING |
| Administrator bootstrap outcome (Step E) | PENDING |
| Restart/redeploy persistence and login survival | PENDING |
| Temporary firewall rules removed | PENDING |
