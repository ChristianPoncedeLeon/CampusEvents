# Campus Events Management System (CEMS)

CEMS is a server-rendered ASP.NET Core MVC/Razor application with ASP.NET Core Identity, EF Core, SQL Server, project-owned CSS and an xUnit test project (Course Project 1).

- **Visitors** browse Published upcoming Events with title/location search, a Category filter, and 10/25/50 page sizes.
- **Participants** register for and cancel places.
- **Organizers** manage their own Events, publish and cancel them, and see their own rosters.
- **Administrators** oversee all Events, cancel Events, grant or remove the Organizer role, and manage Categories.

## Repository layout

| Path | Contents |
| --- | --- |
| `CampusEvents.slnx` | Solution file |
| `src/CampusEvents/` | MVC application (Controllers, Data, Migrations, Models, Security, Services, ViewModels, Views, `wwwroot`) |
| `tests/CampusEvents.Tests/` | Relational (SQL Server), authenticated HTTP, concurrency and diagnostics tests |
| `.github/workflows/cems-ci.yml` | GitHub Actions CI: restore, Release build, SQL Server tests, publish, ZIP and SHA-256 |
| `docs/Project1-Traceability.md` | SRS requirement and acceptance evidence (consolidated; per-lesson records in `docs/lesson-0N-traceability.md`) |
| `docs/Production-Readiness.md` | Operational control register: configuration, privileges, keys, data, logging, dependencies, recovery |
| `docs/Operations-SOP.md` | Deployment standard operating procedure (go/no-go, migration gate, verification, rollback decision) |
| `docs/Recovery-and-Incident-Response.md` | Outage/restore runbook and compromised-Administrator incident playbook |

## Prerequisites (versions used for the Lesson 9 evidence)

| Component | Version |
| --- | --- |
| .NET SDK | 10.0.402 (`dotnet --version`); any 10.0.x SDK that builds `net10.0` |
| Target framework | `net10.0` |
| ASP.NET Core Identity / EF Core SQL Server packages | 10.0.16 |
| EF Core tools | `dotnet-ef` 10.0.16, pinned as a local tool in `dotnet-tools.json` (run `dotnet tool restore`) |
| Database | SQL Server LocalDB (`(localdb)\MSSQLLocalDB`, the default) or SQL Server Express. The evidence was recorded on SQL Server Express 2025 (`MSSQL17`, `.\SQLEXPRESS`) |
| Browsers | Two current major desktop browsers for manual checks (NFR-COM-001) |

## Development configuration

Secrets live in **user secrets**, never in tracked files. From `src/CampusEvents`:

```cmd
dotnet user-secrets init
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=(localdb)\MSSQLLocalDB;Database=CampusEventsDb;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True"
dotnet user-secrets set "SeedAccounts:Organizer:Email" "organizer@campus.local"
dotnet user-secrets set "SeedAccounts:Organizer:Password" "<choose a Development-only password>"
dotnet user-secrets set "SeedAccounts:Administrator:Email" "admin@campus.local"
dotnet user-secrets set "SeedAccounts:Administrator:Password" "<choose a Development-only password>"
```

- With SQL Server Express, use `Server=.\SQLEXPRESS;...` instead.
- Sample Events and the two seed accounts are created **only** when `ASPNETCORE_ENVIRONMENT=Development`. The seeding is idempotent.
- Optional non-secret setting: `RateLimiting:AccountPost:PermitLimit` / `WindowSeconds` set the account-form request budget. The defaults are the lab values: 5 per 60 s for each path and client address.

## Database and application

From the solution root:

```cmd
dotnet tool restore
cd src\CampusEvents
dotnet ef migrations list
dotnet ef database update
dotnet run
```

Stop with Ctrl+C, then return to the solution root with `cd ..\..`. For HTTPS locally, run `dotnet dev-certs https --trust` once, then `dotnet run --launch-profile https`. Open the printed URL and select **Events**.

Never point `dotnet ef database update` at a production database from a developer machine. Production migrations follow [docs/Operations-SOP.md](docs/Operations-SOP.md): reviewed scripts, the deployment principal, and a recovery point first. Never use `EnsureCreated` or drop and recreate a database to "fix" a schema.

## Automated tests

```cmd
dotnet test .\tests\CampusEvents.Tests\CampusEvents.Tests.csproj
```

- Each test creates and drops its own GUID-named database from the real migrations. By default this happens on LocalDB.
- To use another **test-only** SQL Server instance, set `CEMS_TEST_SQLSERVER` to a connection string that targets the `master` catalog. Example: `Server=.\SQLEXPRESS;Database=master;Integrated Security=True;TrustServerCertificate=True`.
- **Never** point it at a database you care about.
- `dotnet test ... --list-tests` shows the discovered cases. Each `[InlineData]` row is a separate case.

### Final-seat verification (two complementary procedures)

1. **Automated:** `CompetingRequests_ForLastSeat_OnlyOnePersists` and the `RegisterAndCapacityEdit_*` cases send competing requests and check the persisted count.
   - The Lesson 9 `Interleaving_*` tests hold the Event row with `UPDLOCK, HOLDLOCK` on a separate connection.
   - They confirm through SQL Server DMVs that the request under test is blocked, then release in both orders.
2. **Manual lock gate (Lesson 7):** in SSMS/sqlcmd, `BEGIN TRAN; SELECT * FROM Events WITH (UPDLOCK, HOLDLOCK) WHERE Id = <id>;`.
   - Submit Register in the browser and observe that it waits. Then `COMMIT` and check the outcome and `Registrations` count.
   - Use a disposable Event only.

## Roles, error handling and security behaviour

- **Role assignment.** Registering an account gives Participant access. The Organizer role is granted by an Administrator (`/AdminUsers`); the Administrator role comes from the Development seed or the operator. Role changes take effect on the next sign-in.
- **Server-side enforcement.** Every protected action is enforced on the server (role, ownership and current-state checks). Every state-changing form posts with an anti-forgery token.
- **Unexpected faults.** Outside Development, an unexpected fault returns HTTP 500 with the generic `Views/Shared/Error.cshtml` page and a *Reference* (trace ID) for correlation. No exception text is shown. Expected refusals keep their own responses (validation 200, Access Denied 403, missing 404, throttled 429).
- **Rate limiting.** Login and account-creation POSTs are rate-limited. Excess requests receive HTTP 429 with `Retry-After`. Identity lockout is deliberately not enabled (`lockoutOnFailure: false`); see Production-Readiness, OPS-ACCOUNT.
- **Logging.** HTTP logging records only the method, path, status and duration. Privileged actions emit bounded security events (actor and target IDs, outcome, trace ID) without rosters or credentials.

Browser, accessibility, security, concurrency and performance checks, with their evidence, are in [docs/Project1-Traceability.md](docs/Project1-Traceability.md).

## Release and deployment

From the solution root:

```cmd
dotnet publish .\src\CampusEvents\CampusEvents.csproj -c Release -o .\artifacts\CampusEvents-Release
tar -cf .\artifacts\CampusEvents-Release.tar -C .\artifacts\CampusEvents-Release .
certutil -hashfile .\artifacts\CampusEvents-Release.tar SHA256
```

- `artifacts/` is ignored by Git. Record the source commit and the digest, as in [docs/Operations-SOP.md](docs/Operations-SOP.md).
- CI (`.github/workflows/cems-ci.yml`) runs on pull requests to `main` and on manual dispatch. It produces `cems-release.zip` and reports its SHA-256 in the run summary.
- The host must supply `ConnectionStrings__DefaultConnection` through its protected configuration, plus `ASPNETCORE_ENVIRONMENT=Production`. It must never receive `SeedAccounts:*`.
- Lesson 10 covers the approved host, the migration gate, deployment and live verification. Operational procedures are in [Production-Readiness](docs/Production-Readiness.md), [Operations-SOP](docs/Operations-SOP.md) and [Recovery-and-Incident-Response](docs/Recovery-and-Incident-Response.md).
