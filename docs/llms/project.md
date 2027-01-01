# DbLive: project setup, packages and pipeline

> One file of the DbLive reference for AI agents. Read https://zacoders.github.io/DbLive/llms.txt first: it has the hard rules ("rule 14") and says when to open which file.
> Sections by file, `https://zacoders.github.io/DbLive/llms/<file>`: `code.md` 6, 7, 18.6; `csharp-api.md` 11.1, 11.2, 11.3, 11.4, 11.5; `database.md` 15, 16; `deployment.md` 10, 12, 18.8; `docker-image.md` 19; `exceptions.md` 17.1; `files-and-settings.md` 4, 9; `migrations.md` 5, 8.6, 18.3, 18.4, 18.7, 18.9; `project.md` 2, 3, 14, 18.1, 18.2, 18.10, 18.11; `rename-column.md` 18.5; `running-tests.md` 8.2; `test-failures.md` 17.2; `test-frameworks.md` 11.6, 13, 18.12; `writing-tests.md` 8.1, 8.3, 8.4, 8.5.

## 2. Packages and requirements

| Package | Purpose | Key API |
|---|---|---|
| `DbLive` | Core engine. Pulled in automatically by the other packages. Embeds the scripts folder that the `.csproj` names in `DbLiveScriptsFolder` in the assembly (Section 3.1). SQL tests in any test framework (Section 11.6). | `DbLiveBuilder`, `DeployParameters`, `IDbLive`, `IDbLiveFixtureBuilder`, `DbLiveTestDatabase`, `DbLiveDeploymentTest` |
| `DbLive.MSSQL` | SQL Server / Azure SQL provider (Microsoft.Data.SqlClient + SMO). | `.SqlServer()`, `MsSqlFixtureBuilder` |
| `DbLive.PostgreSQL` | PostgreSQL provider (Npgsql). | `.PostgreSQL()`, `PostgreSqlFixtureBuilder` |
| `DbLive.xunit.v3` | xUnit **v3** integration (`xunit.v3` 3.0.0 or later): SQL tests as test cases, deployment tests. There is no package for xUnit v2 (Section 13.4). | `[SqlFact]`, `[SqlDeployFact]`, `DbLiveTestFixture`, `DeploymentTest` |
| `DbLive.Testcontainers.MSSQL` | Test database: SQL Server in Docker (Testcontainers). Brings `DbLive.MSSQL` and `Testcontainers.MsSql`; no xUnit dependency. | `MsSqlContainerFixtureBuilder` |
| `DbLive.Testcontainers.PostgreSQL` | Test database: PostgreSQL in Docker (Testcontainers). Brings `DbLive.PostgreSQL` and `Testcontainers.PostgreSql`; no xUnit dependency. | `PostgreSqlContainerFixtureBuilder` |
| `DbLive.Templates` | `dotnet new` template; installed with `dotnet new install`, never referenced by a project. Creates a new solution (Section 18.1). | `dotnet new dblive` |

- Versions: all DbLive packages are released together with one version; use the same version of all of them. A project created by `DbLive.Templates` references the DbLive packages of the template's version. Semantic Versioning, breaking changes only in a major version (`docs/versioning.md`). Before upgrading to a new major version, read "Breaking changes" in the release notes (https://github.com/zacoders/DbLive/releases) and apply the upgrade steps there.
- Target framework: `net10.0`. Every project that references a DbLive package or the SQL project targets `net10.0` or later: the SQL project, its deployer, the test project. On `net8.0` or `net9.0` the restore fails with `NU1202: Package DbLive.MSSQL <version> is not compatible with net8.0`; the last DbLive version for them is 2.0.0. An application that only calls the database references neither, so it can be in any language, or on any .NET version. Native AOT and trimming are not supported (Dapper, the reflection-based JSON of the settings): an application published with `PublishAot=true` fails in `DeployAsync` (Section 3.3).
- Database servers: SQL Server 2016 SP1 or later, Azure SQL Database and Azure SQL Managed Instance; PostgreSQL 13 or later. On an older server the first script that DbLive runs in a transaction fails, PostgreSQL 12 with `42883: function pg_current_xact_id() does not exist`. Upgrade the server; no setting avoids it.
- Npgsql: `DbLive.PostgreSQL` works with 10.0.1 or later and with 11. NuGet takes Npgsql 11 only when the project or another package asks for it. A project with EF Core 10 stays on Npgsql 10: with 11 the restore gives no warning, and `EnsureCreated` and `Migrate` fail with `MissingMethodException: ... NpgsqlConnectionStringBuilder.set_Multiplexing(Boolean)` (verified).
- Logging: none by default; to the console, a delegate, Serilog or `Microsoft.Extensions.Logging`: Section 11.1.

```bash
dotnet add package DbLive.MSSQL                  # or: dotnet add package DbLive.PostgreSQL
dotnet add package DbLive.xunit.v3               # only in the test project, on xUnit v3
dotnet add package DbLive.Testcontainers.MSSQL   # only in the test project, for a test database in Docker; or DbLive.Testcontainers.PostgreSQL
dotnet add package DbLive                        # only in a SQL project without the provider (layout B, Section 3.2)
dotnet new install DbLive.Templates              # the template for a new solution (Section 18.1), not a project reference
```

## 3. Project setup

### 3.1 How the scripts get into the assembly

The `DbLive` package embeds the scripts. The `.csproj` of the SQL project names their folder, relative to the project, and references a DbLive package:

```xml
<PropertyGroup>
  <DbLiveScriptsFolder>Scripts</DbLiveScriptsFolder>
</PropertyGroup>
```

NuGet imports the package's `buildTransitive/DbLive.props` into every project that has `DbLive` in its graph: a direct `PackageReference`, a provider package, `DbLive.xunit.v3`, or a `ProjectReference` to a project with one of them. A project that sets `DbLiveScriptsFolder` gets these items; do not write them into the `.csproj`:

```xml
<EmbeddedResource Include="Scripts\**\*" LogicalName="DbLive/%(RecursiveDir)%(Filename)%(Extension)" WithCulture="false" />
<AssemblyAttribute Include="System.Reflection.AssemblyMetadata"><_Parameter1>ProjectDir</_Parameter1><_Parameter2>$(ProjectDir)</_Parameter2></AssemblyAttribute>
<AssemblyAttribute Include="System.Reflection.AssemblyMetadata"><_Parameter1>DbLiveScriptsFolder</_Parameter1><_Parameter2>Scripts</_Parameter2></AssemblyAttribute>
```

A project without the property gets nothing, not even the metadata, whatever folders it has: the deployer and the test project of layout B, a test project of the application with its own `Scripts` folder. `DbLiveScriptsFolder` has no default; any folder works (`Db`, `Database/Scripts`). Resource names stay relative to it (`DbLive/Migrations/001.migration.sql`), so the relative paths stored in the database do not depend on the folder name.

- Resource names: every file under the folder becomes `DbLive/<path relative to the folder>`. Only resources starting with `DbLive/` are read; `\` in names (from `%(RecursiveDir)` on Windows) is treated as `/`. A file such as `name.fr.sql` or `name.de-DE.sql` stays in the assembly (`WithCulture="false"`); MSBuild would otherwise treat it as a localized resource and move it to a satellite assembly.
- `ProjectDir` and `DbLiveScriptsFolder` are used only by `[SqlFact]` discovery for "go to source" (Section 13.2).
- A `.csproj` that sets `DbLiveScriptsFolder` and embeds the scripts itself as well (an `EmbeddedResource` with `LogicalName="DbLive/..."`, or any `EmbeddedResource` of the same files) fails the build: `The DbLive package embeds the scripts of the 'Scripts' folder named by <DbLiveScriptsFolder> in the assembly, and <project>.csproj embeds N DbLive script(s) too. Remove the DbLive block from <project>.csproj ...`. Remove the `EmbeddedResource` and the `ProjectDir` `AssemblyAttribute`. A leftover `ProjectDir` item alone does not fail the build; remove it too. To embed the scripts in the `.csproj` yourself, leave out `DbLiveScriptsFolder` and write the items above.
- Upgrading from 1.5.0 or earlier, which copied the scripts to the output folder: remove the `ClearOutput` target, the `None` items that copy `Scripts` and the `ProjectDir` `AssemblyAttribute` from the `.csproj`, and add `<DbLiveScriptsFolder>Scripts</DbLiveScriptsFolder>`. No checksum changes and no code runs again.

### 3.2 Layouts

**A. One project** (scripts and deployer together; this is what `dotnet new dblive`, DemoMSSQL and Demo.PostgreSQL.Chinook do):

```
MyDb/
  MyDb.csproj          <- OutputType Exe, <DbLiveScriptsFolder>Scripts</DbLiveScriptsFolder>, references DbLive.MSSQL, which embeds Scripts/ (3.1)
  Program.cs           <- deployer
  Scripts/
    settings.json      <- optional
    Migrations/        <- all folders are optional
    Code/
    Tests/
    BeforeDeploy/
    AfterDeploy/
```

**B. Separate projects** (recommended for larger solutions):

```
MyDb/            class library: Scripts/ + an empty marker class; <DbLiveScriptsFolder>Scripts</DbLiveScriptsFolder>, references DbLive, which embeds Scripts/ (3.1)
MyDb.Deploy/     console app: references MyDb and DbLive.MSSQL; Program.cs
MyDb.Tests/      xUnit v3 test project: references MyDb, DbLive.xunit.v3, DbLive.Testcontainers.MSSQL (brings DbLive.MSSQL)
```

Get the SQL project's assembly through a type in it, for example `public sealed class MyDbMarker { }` and `typeof(MyDbMarker).Assembly`. `Assembly.Load("MyDb")` also works when the project is referenced.

### 3.3 Deployer (`Program.cs`)

```csharp
using DbLive;
using DbLive.MSSQL;          // DbLive.PostgreSQL for PostgreSQL
using System.Reflection;

string connectionString = Environment.GetEnvironmentVariable("MYDB_CONNECTION_STRING")
    ?? "Server=localhost;Database=MyDb;Trusted_Connection=True;TrustServerCertificate=True;";

bool breaking = args.Contains("--breaking");

IDbLive deployer = new DbLiveBuilder()
    .LogToConsole()
    .SqlServer()                                   // or .PostgreSQL()
    .SetDbConnection(connectionString)
    .SetProject(Assembly.GetExecutingAssembly())   // layout B: typeof(MyDbMarker).Assembly; reads the scripts embedded in it, see 3.4
    .CreateDeployer();

await deployer.DeployAsync(breaking
    ? DeployParameters.Breaking
    : DeployParameters.Default);
```

A deployer written as a file-based app of .NET 10 (`dotnet run deploy.cs` with `#:package DbLive.MSSQL@<version>`) needs `#:property PublishAot=false`: a file-based app sets `PublishAot=true` by default, which turns off dynamic code and the reflection of `System.Text.Json`, and `DeployAsync` fails with `PlatformNotSupportedException: Dynamic code generation is not supported on this platform.` or `InvalidOperationException: Reflection-based serialization has been disabled for this application.` (verified with the .NET 10.0.404 SDK).

An unhandled exception gives a non-zero exit code, so CI steps fail correctly. The deployer does not run the SQL tests: a deployment never runs them, and a production deployer must not (rule 12). They run in the test project (Section 13; another test framework than xUnit: Section 8.2); do not add `RunAllTestsAsync()` to the deployer.

`DeployParameters.Default` does not create the database (`CreateDbIfNotExists` is off), so the database must exist; otherwise `DatabaseNotFoundException`. For a local or test database deploy with `DeployParameters.Default with { CreateDbIfNotExists = true }`; never in a production deployer (rule 18).

### 3.4 Where DbLive reads scripts from (`SetProject`, `SetScriptsFolder`)

| Call | Scripts are read from | Typical use |
|---|---|---|
| `SetProject(Assembly projectAssembly)` | the resources of `projectAssembly` named `DbLive/...` (Section 3.1) | Deployers and test projects |
| `SetScriptsFolder(string scriptsPath)` | the folder; a relative path is resolved against the current directory | Scripts that are not built into an assembly. A project without .NET: Section 19 |

Notes:
- `SetProject` does not depend on the current working directory or on files next to the application: the dll you build is what gets deployed, also after `dotnet publish` or in a Docker image. A script change needs a build; Visual Studio, `dotnet run` and `dotnet test` build first.
- `SetProject` throws `ScriptsNotEmbeddedException` (it names the assembly and lists what to check: `DbLiveScriptsFolder` in the `.csproj`, a DbLive package reference, the folder) when the assembly has no `DbLive/` resources, instead of deploying an empty project. A provider assembly (`DbLive.MSSQL`, `DbLive.PostgreSQL`) passed by mistake throws it too: its own scripts are named `DbLive.Internal/...`.
- `SetScriptsFolder` throws `DirectoryNotFoundException` when the folder does not exist. A builder reads the project once, on first use: create a new builder to deploy files changed since. A read that failed (a file locked by an editor) is tried again by the next deployment.
- Both calls give the same scripts, identified by their path relative to the scripts folder, with `/` on every OS and ignoring case (stored in lower case, Section 15). Two files whose paths differ only by case fail the deployment (Section 4). The log names the source: `Starting project deploy from MyDb.dll.` or the folder path.

## 14. ProjectId

- Optional but recommended (rule 17) `"ProjectId"` in `settings.json`, max 128 characters (a longer one is an error of `settings.json`: every deployment and test run fails with `InvalidProjectSettingsException`, Section 9.1), case-insensitive: stored in lower case (.NET `ToLowerInvariant()`) in `dblive.version.project_id`, and compared in that form.
- Not set, empty or whitespace: no validation, and every deployment logs a warning: `ProjectId is not set in settings.json, so nothing stops this project from being deployed to the database of another project. ...` `RunAllTestsAsync` does not log it.
- Set, and the database has no stored value: the value is stored right after the self-deployment (first deployment binds the database).
- Set, and the stored value differs: `ProjectIdMismatchException`, nothing is deployed. The check runs before the self-deployment, so a newer DbLive pointed at the database of another project does not upgrade its `dblive` tables either.
- Before the SQL tests (`RunAllTestsAsync`, Section 8.2) the value is only compared, never stored: a database with another value or with none fails with `ProjectIdMismatchException` and no test runs. A deployment of the project stores the value, so this stops only tests run against a database the project was not deployed to.
- `settings.json` is the same file for every environment, so the value identifies the **project**, not the environment. It protects against pointing project A's deployer at project B's database (a common mistake when several services share one server). It does not distinguish staging from production.
- A database holds one DbLive project. Another project deployed to it fails before any of its scripts runs: with `ProjectIdMismatchException` when the database is bound to another `ProjectId`, otherwise with `DatabaseAheadOfProjectException` (Section 5.2) once the database has migration versions that the project does not have.
- To rebind a database on purpose: `update dblive.version set project_id = null;` then deploy.

### 18.1 Add DbLive to a new solution
With the template, one command does steps 1-4:

```bash
dotnet new install DbLive.Templates
dotnet new dblive -n MyDb --provider mssql       # or --provider postgresql; default mssql
```

It creates the folder `MyDb/` (or the `-o` folder) with:

| Created | Content |
|---|---|
| `MyDb.slnx` | Both projects. |
| `MyDb/` | Layout A (Section 3.2), `net10.0`, `<DbLiveScriptsFolder>Scripts</DbLiveScriptsFolder>`, references the provider package. `Program.cs`: the deployer for a local database, `DeployParameters.Default with { CreateDbIfNotExists = true }` (remove `CreateDbIfNotExists` before deploying to production, rule 18). `Scripts/settings.json`: `ProjectId` = the name in lower case. `Scripts/Migrations/<yyyyMMddHHmmss>.users.sql` (UTC time of creation): a users table with a check constraint on the name. `Scripts/Code/`: SQL Server `dbo.GetUser.sql` + `dbo.GetUser.test.sql`, PostgreSQL `get_user.sql` (a function) + `get_user.test.sql`. `Scripts/Tests/user-name-is-required.sql`: a test of a data rule, which expects the error of the check constraint (`expect`, Section 8.3). |
| `MyDb.Tests/` | xUnit v3 (`xunit.v3.mtp-off`, so `dotnet test` needs no `global.json`), `net10.0`, references `MyDb`, `DbLive.xunit.v3` and `DbLive.Testcontainers.MSSQL` (or `.PostgreSQL`). `SqlTests.cs`: `SqlTestFixture` on the container builder (13.1) and the `[SqlFact]` class (13.2). `DeploymentTests.cs`: the `[SqlDeployFact]` class (13.3). |

- `-n` is used as it is for the folders, project files, `Assembly.Load("<name>")` and the SQL Server database name in `Program.cs`; the PostgreSQL database name and the `ProjectId` take it in lower case; namespaces take the identifier form (`Contoso.Billing-Db` → `Contoso.Billing_Db.Tests`). Without `-n`, the name of the output folder.
- `dotnet test` in the solution folder runs 3 tests (2 SQL test files and the deployment test); Docker must be running. `dotnet run --project MyDb` deploys to the local database of `Program.cs`.
- The example scripts can be changed or deleted until a migration is deployed to a database that is kept (rule 1); the test databases are dropped. Version new migrations with timestamps too (Section 5.1): a lower version such as `002` would run before the example migration on a new database.

Without the template:
1. Create the SQL project (class library or console app) with a `Scripts` folder. Its `.csproj` sets `<DbLiveScriptsFolder>Scripts</DbLiveScriptsFolder>` and references the provider (layout A) or `DbLive` (layout B), which embeds the folder (3.1); add no other DbLive items to the `.csproj`.
2. Create `Scripts/Migrations/<yyyyMMddHHmmss>.<name>.sql` with the first change, and `Scripts/settings.json` with `ProjectId` (rule 17), optionally `"EnforceTimestampVersion": true`.
3. Create the deployer (3.3).
4. Create the xUnit v3 test project (packages: Section 13) that references the SQL project, `DbLive.xunit.v3`, and `DbLive.Testcontainers.MSSQL` (or `DbLive.Testcontainers.PostgreSQL`), with a one-line fixture on `MsSqlContainerFixtureBuilder` (13.1) and the `[SqlFact]` and `[SqlDeployFact]` classes (Section 13). On MSTest: Section 18.12.

### 18.2 Add DbLive to an existing database (brownfield)
The project builds a new database with the schema of production, and its first deployment changes no table of production. DbLive has no baseline command: the first migration creates only what is missing. This is done once: write a script that sorts an export of the schema into the files (verified on SQL Server 2025 and PostgreSQL 19). A whole first migration: [existing-database.md](https://raw.githubusercontent.com/zacoders/DbLive/main/docs/existing-database.md).

1. **Project**: from the template (18.1). Delete its example scripts, keep `settings.json` with the `ProjectId`, remove `CreateDbIfNotExists` from `Program.cs` (rule 18).
2. **Export**. Leave out users, roles and permissions (production keeps its own: `create or alter` and `create or replace` do not change them, a `drop function` and `create` in a code file loses them; the roles and permissions of the application come into the project afterwards, Section 16) and the history table of the old migration tool (`__EFMigrationsHistory`, `flyway_schema_history`).
   - SQL Server: `dotnet tool install -g microsoft.sqlpackage`, then `sqlpackage /Action:Extract /SourceConnectionString:"..." /TargetFile:export /p:ExtractTarget=SchemaObjectType` writes one file per object, `dbo/Tables/Users.sql`, as a SQL project has them (Git Bash: set `MSYS2_ARG_CONV_EXCL='*'`, or it changes `/p:`). A table file has its foreign keys inside `create table`, its indexes and triggers after it. `Security/` has the schemas too, next to users and roles.
   - PostgreSQL: `pg_dump --schema-only --no-owner --no-privileges -f export.sql "host=<server> dbname=<database> user=<user> password=<password>"`. It rejects a connection string for Npgsql, such as the one of `Program.cs`: `invalid connection option "Host"` (verified). The comment before each object says what it is: `-- Name: users; Type: TABLE; Schema: public`. Leave out `\restrict` and `\unrestrict` (`42601: syntax error at or near "\"`) and the `SET` lines between the objects (not the ones in a function).
3. **First migration**, `001.baseline.sql` (later versions can be timestamps, which are greater): everything that is not code, each object with a guard. The order: schemas, types and sequences, functions that tables use, tables, indexed views, foreign keys.
   - A table: one guard for all it has, `if object_id('dbo.Users') is null begin create table ...; create index ...; end`. PostgreSQL: `do $baseline$ begin if to_regclass('public.users') is null then create table ...; alter table ... add constraint ...; create index ...; end if; end $baseline$;`, with its comments and the sequence of a `serial` or identity column; a sequence of its own goes before the tables. No guard for each constraint by name: SQL Server names an unnamed one differently in every database (`DF__Users__Name__4E88ABD4`) → `Column already has a DEFAULT bound to it.`
   - All foreign keys at the very end (cut them out of the exported `create table`), so that the order of the tables and a cycle do not matter. SQL Server: `if not exists (select * from sys.foreign_key_columns where parent_object_id = object_id('sales.Orders') and col_name(parent_object_id, parent_column_id) = 'UserId') alter table ...`, which finds an unnamed one too. PostgreSQL: `if not exists (select from pg_constraint where conrelid = 'sales.orders'::regclass and conname = 'orders_user_id_fkey')`, in a `do` block.
   - A function that a table uses (a check, a default, a computed column) is a part of the table, not code; search the scripts of the tables and indexes for the names of all functions. `if object_id('dbo.IsValidPhone') is null exec('create function ...')`. In `Code/` it would come after the table, and `create or alter` fails: `Cannot ALTER 'dbo.IsValidPhone' because it is being referenced by object 'CK_Phone'.`
   - An indexed view (SQL Server) stores rows and is not code (Section 16): `if object_id('dbo.UserTotals') is null begin exec('create view dbo.UserTotals with schemabinding as ...'); create unique clustered index ...; end`, after the tables. To find them, search `Views/` of the export for `CREATE UNIQUE CLUSTERED INDEX`. With the guard the first deployment keeps the index of production (verified); a file in `Code/` drops it or builds it again, and writes to the tables wait for the build.
   - Others: `schema_id`, `type_id`, `object_id` (a sequence); `create schema if not exists`, `to_regtype`, `to_regprocedure('public.f(text)')`.
4. **`Code/`**: every other procedure, function, view (without an index) and trigger, one file each, with `create or alter` / `create or replace` (a trigger on PostgreSQL 13: `drop trigger if exists` and `create trigger`). PostgreSQL: rewrite a `begin atomic ... end` body as `as $$ ... $$` (Section 6).
5. **`dotnet test`**: the deployment test builds a new database. A view or table-valued function that reads another database fails there: create that database in a fixture builder of your own (Section 13.1).
6. **Compare** the new database with production once, because a guard does not see a table that differs: your own script, a tool, or two exports. For the export create an empty local database and deploy to it with the connection string of `Program.cs`. Only what you left out or rewrote may differ. Not in the exports: permissions and database options, such as the collation. SQL Server: `diff -r -b -x 'dblive*' export export-new`. PostgreSQL: the command of step 2 with `--exclude-schema=dblive`, and sort the lines of both files, as `pg_dump` changes the order of the objects.
7. **Tests** (rule 23): first the simplest one for every object in `Code/` (of a function in the migration: in `Tests/`). One that fails shows an object that is broken, needs rows or reads another database. An object that is broken in production too: correct it, or leave its file out of the project and drop it later; a failed test also fails the deployment test. Tests of the rows come with the first change of an object.
8. **Deploy** to a copy of production, then to production. Compare exports of the copy before and after: no table differs. The first deployment runs every file of `Code/`, and so replaces a procedure that was changed in production after the export: export the code again right before it.

Several services with migrations of their own for one database become one project: one first migration for each (`001.orders.sql`, `002.billing.sql`), all foreign keys at the end of the last one, one folder in `Code/` for each. The services stop running their own migrations. Not a project for each: they depend on each other through the tables, and a database holds one project (Section 14).

An old script that is not UTF-8 fails with `FileNotUtf8Exception`: convert it (Section 4).

### 18.10 CI/CD pipeline
Without .NET: the same steps with the commands of the Docker image, Section 19.

1. Build.
2. `dotnet test` (Testcontainers): runs `[SqlDeployFact]` (release, breaking phase, breaking phase again with the schema check, all SQL tests) and `[SqlFact]` tests.
3. Deploy the database: `dotnet MyDb.Deploy.dll` with `DeployParameters.Default`. The deployer does not run the SQL tests (step 2 did).
4. Deploy the application; old and new versions run side by side.
5. Remove the old application.
6. Deploy breaking changes: `dotnet MyDb.Deploy.dll --breaking` (`DeployParameters.Breaking`), with the same build as step 3, once the release is confirmed. Run it only when step 3 succeeded for this build: if step 3 did not complete, it fails with `CodeNotDeployedException` only when the build added or changed a code file (Section 5.5). Up to this step a rollback is a rollback of the application (steps 4–5); after it, fix forward (Section 18.8).

**A value that differs between environments** (the address of an API, an email address) is not in a script (rule 26): the scripts are the same in every environment, and the tests check them as they are. A step of the pipeline of its own, after step 3 and before step 4, writes it into a table that a migration created with its row: `update dbo.Settings set ApiUrl = @ApiUrl`. The pipeline has the value of each environment, as it has the connection string. The step does not go through DbLive, and it can run again on every release.

Steps 3 and 6 of one database never overlap, also across pipeline runs: a deployment that starts while another one runs fails with `DeploymentInProgressException` (Section 12.1). In GitHub Actions put every job that deploys the database into one `concurrency` group with `cancel-in-progress: false` (`concurrency: { group: deploy-mydb-production, cancel-in-progress: false }`): a later run waits for the running one, and cancelling a running deployment would stop it halfway.

Production settings (the defaults are the safe values, except `ProjectId`):
- `ProjectId` set in `settings.json` (rule 17, Section 14).
- `CreateDbIfNotExists = false` (default): the production database is created outside DbLive, and the deployer's login needs no permission to create databases (rule 18). With `true` a typo in the database name of the connection string creates an empty database and deploys the whole schema into it.
- `RepairMigrationChecksums = false` (default); `true` only for one deployment after checking that the database matches the files (Section 18.9).
- `MigrationChecksumMode: Strict` (default).
- `TransactionWrapLevel: Migration` (default); `None` in the item settings of a script that cannot run in a transaction (Section 18.7). Not `Deployment`: it holds locks for the whole deployment and deploys code single-threaded (Section 10).
- `MigrationTimeout` (default 12 hours) and `CodeItemTimeout` (default 30 seconds) as the release window allows; `Timeout` in the item settings of a longer migration script (Section 9.3).
- No `RunAllTestsAsync()` in the deployer (rule 12).

### 18.11 Local development loop
Run the xUnit tests: each `[SqlFact]` test can be run and debugged from Test Explorer, against a new database the fixture deploys. To work with a local database, run the deployer against it (`CreateDbIfNotExists = true`); it does not run the tests. The scripts are read from the SQL project's dll; Test Explorer, `dotnet test` and `dotnet run` build first, so edits are picked up on the next run.

While you change one object, run only its tests: `dotnet test --filter "DisplayName~get_user"` (MSTest: `Name~get_user`), without `--no-build`, and check that the output counts them (Section 13.2). Run all tests at the end.
