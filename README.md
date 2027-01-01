# DbLive

[![NuGet](https://img.shields.io/nuget/v/DbLive.svg)](https://www.nuget.org/packages/DbLive)
[![CI](https://github.com/zacoders/DbLive/actions/workflows/cicd.yml/badge.svg?branch=main)](https://github.com/zacoders/DbLive/actions/workflows/cicd.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

**Develop the database on its own, and verify every change.** DbLive is a .NET library for SQL Server and PostgreSQL: versioned migrations, code deployment, SQL unit tests and zero-downtime releases in one workflow.

With DbLive the database is a **separate service**: a project with its own interface, tests and releases. You, or your AI agent, change it without the code of the applications that use it, and these can be in any language. One command, `dotnet test`, builds a new database from your scripts and shows whether the change is right:

- **The deployment**: the project is deployed as in production, the release and then the breaking phase.
- **The objects**: to check a procedure, function or view, write the simplest test, one that runs it. A successful deployment does not show that it works: the server creates a procedure that reads a missing table, and the first call fails.
- **The data**: tests check constraints, reference data and data rules, and a migration that moves rows is tested on rows prepared for it.

```sql
-- GetUser.test.sql: the simplest test
exec dbo.GetUser @UserId = 1;
select 'no-error' as assert;
```

Every test is isolated and leaves nothing behind, and a failed one says what differs, by row and column.

One DbLive project per database: the applications are its clients, and a release does not stop them. The model is optional: you can use DbLive as an ordinary migration tool and adopt the rest later.

> **The idea:** [Database as a Service](docs/database-as-service.md) explains the model, zero-downtime releases and the ways to use DbLive.
>
> **Using an AI coding assistant?** Give it [llms.txt](https://zacoders.github.io/DbLive/llms.txt), the reference written for agents: the hard rules on one page, and a list of files with the details, one topic each.

---

## Safe by default

A deployment stops before any of your scripts runs when:

- **an older build is deployed**: the database has migrations the build lacks → `DatabaseAheadOfProjectException`, nothing changes. DbLive does not roll back a database: before the breaking phase a release is rolled back by rolling back the application ([Roll back a release](docs/deployment/migrations.md#roll-back-a-release)).
- **an applied migration was edited** → `MigrationChecksumMismatchException` (`MigrationChecksumMode` is `Strict` by default).
- **the database belongs to another project** → `ProjectIdMismatchException`, once the project sets `ProjectId` in `settings.json`.

Destructive changes run only in a separate breaking deployment (`DeployBreaking = true`). A deployment never runs SQL tests: they run in `dotnet test` against a disposable database.

## Status

Actively developed. Every merge to `main` is published to NuGet (the current version is on the badge above). Breaking changes come only in a major version, with the upgrade steps in the [release notes](https://github.com/zacoders/DbLive/releases); see the [versioning policy](docs/versioning.md). Targets .NET 10; supports SQL Server 2016 SP1 or later, Azure SQL and PostgreSQL 13 or later. License: [MIT](LICENSE).

---

## Features

| Area | Description |
|------|-------------|
| **Migrations** | Versioned schema changes; ordered, repeatable deployments. |
| **Code** | Deploy stored procedures, views, functions, and other code objects separately from migrations. |
| **SQL tests** | Write tests in SQL; run them as normal C#/xUnit tests in Visual Studio or CI, against a temporary database built from your scripts (Docker or a local server). |
| **Breaking changes** | Deploy breaking changes in a dedicated phase (e.g. after app rollout). |
| **Rollback** | Roll back the application, not the database: before the breaking phase the database serves both versions. A wrong migration is fixed by a new one; an older build deployed by mistake fails and changes nothing. |
| **CI/CD** | Works with GitHub Actions, Azure DevOps, TeamCity, Jenkins, or any build system that runs `dotnet`. |

---

## Quick start

### With the template

```bash
dotnet new install DbLive.Templates
dotnet new dblive -n MyDb               # SQL Server; --provider postgresql for PostgreSQL
cd MyDb
dotnet test                             # runs the SQL tests against a database in Docker
dotnet run --project MyDb               # deploys to the local database named in MyDb/Program.cs
```

The template creates a solution with two projects:

- `MyDb`: the SQL in `Scripts/` (a migration, a procedure with its test, a data rule test, `settings.json` with the `ProjectId`) and the deployer `Program.cs`.
- `MyDb.Tests`: every SQL test file as an xUnit v3 test case, and the deployment test, which deploys the project as production does: the release, then the breaking phase twice. The database runs in Docker (Testcontainers), so Docker must be running.

The projects reference the DbLive packages of the template's version; `dotnet new install DbLive.Templates` updates it.

### Without .NET

A project in Python, Go or any other language needs only Docker and a folder of scripts. The image has the commands `deploy` and `test`:

```bash
export DBLIVE_CONNECTION="postgresql://user:password@host:5432/app"
docker run --rm -v ./db:/scripts:ro -e DBLIVE_CONNECTION ghcr.io/zacoders/dblive:3 test --provider postgresql
docker run --rm -v ./db:/scripts:ro -e DBLIVE_CONNECTION ghcr.io/zacoders/dblive:3 deploy --provider postgresql
```

Docker Compose, CI and production: [Without .NET: the Docker image](docs/docker.md).

### By hand

The steps below set up the SQL project and the deployer without the template; the test project is in [SQL testing](#sql-testing).

#### 1. Install packages

The SQL project is a console project, which is also the deployer. Create one, or use an existing one:

```bash
dotnet new console -n MyDb
cd MyDb
dotnet add package DbLive.MSSQL      # or DbLive.PostgreSQL; brings the DbLive package
```

In the test project, for SQL unit tests:

```bash
dotnet add package DbLive.xunit.v3               # for xUnit v3
dotnet add package DbLive.Testcontainers.MSSQL   # or DbLive.Testcontainers.PostgreSQL: the test database runs in Docker
```

Name the scripts folder in the `.csproj` of the project:

```xml
<PropertyGroup>
  <DbLiveScriptsFolder>Scripts</DbLiveScriptsFolder>
</PropertyGroup>
```

The DbLive package embeds all files of that folder in the project assembly when the project builds, so the dll you build is the dll you deploy.

#### 2. Add SQL scripts to your project

Organize scripts in folders (the names of the folders are configurable):

```
Scripts/
  Migrations/
    001.users_table.sql
    002.orders_table.sql
    003.new_indexes.sql
  Code/
    get_user_sp.sql
    get_user_sp.test.sql
    update_order_sp.sql
    update_order_sp.test.sql
  Tests/
    admin_must_exist.test.sql
    unique_user_name.test.sql
  settings.json
```

`settings.json` names the project, so the deployer of another project cannot deploy into its database ([ProjectId](docs/features/project-id.md)):

```json
{
  "ProjectId": "my-app-db"
}
```
#### 3. Configure and run deployment
Microsoft SQL Server example:
```csharp
// Program.cs

using DbLive;
using DbLive.MSSQL;
using System.Reflection;

string dbCnnString = "Server=localhost;Database=MyDb;Trusted_Connection=True;TrustServerCertificate=True;";

var builder = new DbLiveBuilder()
	.LogToConsole()
	.SqlServer()
	.SetDbConnection(dbCnnString)
	.SetProject(Assembly.GetExecutingAssembly());

await builder.CreateDeployer().DeployAsync(new DeployParameters
{
	CreateDbIfNotExists = true, // a local database; off by default, keep it off in production
	DeployCode = true,
	DeployMigrations = true
});
```

See the **Demo** projects in this repository (`src/Demo`) for full examples with MSSQL and PostgreSQL.

---

## Project structure

DbLive expects a clear separation of **migrations**, **code**, and **tests**. You can override the names of the folders via `settings.json` next to your scripts.

| Folder | Purpose |
|--------|--------|
| **Migrations** | Schema and data changes in version order. Optional `*.breaking.sql` per version for breaking changes, and `*.test.sql` for [tests of a data move](docs/unit-testing/migration-tests.md). |
| **Code** | Stored procedures, views, functions, etc. Paired `*.test.sql` files run as unit tests, paired `*.breaking.sql` files drop old object versions in the breaking phase. |
| **Tests** | Standalone SQL tests (e.g. cross-object checks, data rules). |
| **BeforeDeploy** / **AfterDeploy** | Scripts run on every deployment, before migrations or after breaking changes (optional; must be idempotent). |

Naming examples:

- Migrations: `001.users.sql`, `002.phones.sql`, `002.breaking.sql`
- Tests of a migration: `002.setup.test.sql` (its data), `002.phones-moved.test.sql`
- Code: `GetUser.sql`, `GetUser.test.sql`, `GetUser.breaking.sql`
- Tests: every `.sql` file in `Tests`; in `Code`, every `*.test.sql` file: it is a test and is not deployed as code

The type is the last part of the name in every folder. A name that DbLive does not recognize stops the deployment with an error that gives the right name.

---

## SQL testing

DbLive lets you **write tests in SQL** and run them as normal C# tests:

- In **Visual Studio** Test Explorer
- In **CI** (e.g. `dotnet test`)
- With the same tooling as the rest of your solution
- Against a **temporary database** built from your scripts, in Docker (Testcontainers) or on a local server, and dropped after the run: no shared test database to maintain

Use SQL tests to:

- Verify stored procedures and views
- Check data rules and constraints
- Test a migration that moves data, on rows prepared for it ([below](#tests-of-a-migration))

Tests are plain SQL. DbLive.xunit.v3 provides the `[SqlFact]` attribute and fixture for xUnit v3, so each SQL test file becomes a test case; for MSTest there is a [recipe](docs/unit-testing/index.md#mstest). The fixture is one line; `DbLive.Testcontainers.MSSQL` starts SQL Server in Docker for it ([Unit Testing](docs/unit-testing/index.md#running-tests-in-visual-studio-and-ci-xunit)):

```csharp
public class MyDbTestFixture()
    : DbLiveTestFixture(new MsSqlContainerFixtureBuilder(Assembly.Load("MyDb")), dropDatabaseOnComplete: true);
```

### Test structure

Each `.test.sql` file is a standalone test with Arrange / Act / Assert sections. When the act itself returns the rows to check, Act and Assert are one section:

```sql
-- Arrange
set identity_insert dbo.Users on;

insert into dbo.Users ( UserId, Name )
values ( 10, 'TestUser10' )

-- Act / Assert

-- Actual
exec dbo.GetUser @UserId = 10

select assert = 'rows'

-- Expected
select 10 as UserId, 'TestUser10' as Name
```

### Supported assertions

Assertions are defined by returning a result set whose first column is named `assert`. Every test needs one, or an `expect` result set for a [test of an error](#expected-errors): a test with neither fails.

| Assert | Description |
|--------|-------------|
| `rows` | Compare columns and row values with expected result sets; the number of result sets and rows must match too. |
| `rows-with-schema` | Compare columns, row values, and SQL types. |
| `rows-unordered` | Like `rows`, with the rows in any order: for code that has no `order by`. |
| `rows-with-schema-unordered` | Like `rows-with-schema`, with the rows in any order. |
| `has-rows` | Pass if at least one row is returned. |
| `row-count=N` | Pass if exactly N rows are returned. |
| `single-row` | Shortcut for `row-count=1`. |
| `empty` | Shortcut for `row-count=0`. |
| `no-error` | Pass if the script completes without an error (you can use `THROW` for custom checks). |

Examples:

```sql
-- exact values
exec dbo.GetUser @UserId = 10
select assert = 'rows'
select 10 as UserId, 'TestUser10' as Name
```

```sql
-- row count
exec dbo.GetUser @UserId = -999
select assert = 'row-count=0'
```

```sql
-- type-aware comparison
select dbo.GetFullName('first', 'last')
select assert = 'rows-with-schema'
select cast('first last' as nvarchar(255))
```

```sql
-- custom assertion using throw
declare @cnt int = (
    select count(*)
    from dbo.Users
    where Name = 'Admin'
)

if @cnt != 1 throw 50000, 'Expected one admin user.', 0

select assert = 'no-error'
```

### Expected errors

A test that the code raises an error states it before the act, and needs no assert:

```sql
select 'error' as expect, 'Id must be positive.' as message

exec dbo.AddOrder @CustomerId = 1, @Id = -1
```

`message` is a part of the text of the error, for a violated constraint its name. `code` is the error number, on PostgreSQL the SQLSTATE. Give one of them or both: `select 'error' as expect` alone fails, and the message has the line to paste.

### Shared test data with `setup.test.sql`

You can place `setup.test.sql` in any folder with tests, in `Tests` or next to code tests in `Code`. It is executed before each test in that folder, so one setup script can be reused by many tests. It is never a test itself and never deployed as code.

```text
Scripts/
  Tests/
    Orders/
      setup.test.sql
      select-order.test.sql
      update-order.test.sql
```

Example test that relies on the folder setup:

```sql
-- Arrange
-- Note: Test data was prepared in setup.test.sql file.

-- Act / Assert
select OrderId from dbo.Orders

select assert = 'row-count=3'
```

### Tests of a migration

In a test database the migrations run on empty tables, so a migration that loses rows passes every other test. Put the rows into `<version>.setup.test.sql` and the check into `<version>.<name>.test.sql`, next to the migration:

```text
Scripts/
  Migrations/
    007.migration.sql
    007.setup.test.sql           rows in the schema before migration 7
    007.phones-moved.test.sql    the check after it, with the same assertions
```

`[SqlFact]` runs each such test in a new database: the earlier versions, the rows, the migration, the check. A deployment never runs them. See [Migration Tests](docs/unit-testing/migration-tests.md).

### Test isolation and rollback

Each SQL test runs inside a transaction. The transaction is always rolled back after test execution.

- `setup.test.sql` and the test script run in the same transaction.
- Test data is isolated between tests.
- No manual cleanup is needed.
- Tests are safe to re-run repeatedly.

> SQL becomes a first-class, testable citizen in your solution.

![Visual Studio Tests](docs/visual-studio-tests.png)

---

## Deployment flow

See [Database as a Service](docs/database-as-service.md) for why breaking changes run in a separate phase and how migrations, code, and applications fit together.

A single `DeployAsync` run typically does (in order):

1. **Checks** — `ProjectId`, settings, every migration version applied to the database is in the build (otherwise `DatabaseAheadOfProjectException`), checksums of applied migrations
2. **BeforeDeploy** — scripts that run before migrations, on every deployment
3. **Migrations** — apply pending migrations in version order
4. **Code** — deploy or update code objects (procedures, views, etc.)
5. **Breaking changes** — breaking scripts of the code folder and of migrations (if enabled, and only after the code of this build is deployed)
6. **AfterDeploy** — scripts that run at the end, on every deployment

You control what runs via `DeployParameters` (e.g. `DeployMigrations`, `DeployCode`, `DeployBreaking`). Presets like `DeployParameters.Default` and `DeployParameters.Breaking` are available.

SQL tests are not part of a deployment: they run as xUnit tests (`dotnet test`) against a disposable database, so a production deployer does not run them.

### Typical CI/CD pipeline

DbLive fits into a release pipeline like this:

1. **Build** — compile the solution
2. **Run tests** — `dotnet test` runs the C# and the SQL tests; the test fixtures deploy the database into a Docker container (Testcontainers) and drop it afterwards
3. **Deploy database** — migrations and code (`DeployParameters.Default`)
4. **Deploy application** — new app version; old and new versions run side by side
5. **Drop old application** — remove the previous app version
6. **Deploy breaking changes** — run the deployer with `DeployParameters.Breaking` when the old app is gone and the release is confirmed

Until step 6 a release is rolled back by rolling back the application; the database stays. After it, fix forward ([Roll back a release](docs/deployment/migrations.md#roll-back-a-release)).

The settings of a production deployment (`ProjectId`, database creation, transactions, timeouts) are collected in [Production](docs/deployment/index.md#production).

---

## Supported databases

| Engine | Package | Status |
|--------|---------|--------|
| Microsoft SQL Server / Azure SQL | `DbLive.MSSQL` | Supported: SQL Server 2016 SP1 or later, Azure SQL Database, Azure SQL Managed Instance |
| PostgreSQL | `DbLive.PostgreSQL` | Supported: PostgreSQL 13 or later |

---

## Design goals

DbLive design follows [zero-downtime, backward-compatible delivery](docs/database-as-service.md).

- **Database is not a special snowflake** — it is code: versioned in repo, reviewed, and deployed like application code.
- **SQL is testable** — procedures, views, and migrations can have automated tests.
- **Deployments are predictable** — same order, same scripts, same outcome in dev and prod.
- **Releases roll forward** — until the breaking phase a release is rolled back by rolling back the application, because the database serves both versions; a wrong migration is fixed by a new one.
- **Mistakes are refused** — an older build, an edited applied migration or the wrong database stops the deployment before anything changes.

---

## Demo and examples

This repository includes working demos under **`src/Demo`**:

- **DemoMSSQL** — MSSQL with migrations, code, tests, BeforeDeploy/AfterDeploy, and breaking changes
- **DemoMSSQL.Tests** — xUnit v3 + `[SqlFact]` + Testcontainers
- **DemoMSSQL.MSTest.Tests** — the same SQL tests on MSTest + Testcontainers
- **Demo.PostgreSQL.Chinook** — PostgreSQL sample (Chinook demo database)
- **Demo.PostgreSQL.Chinook.Tests** — PostgreSQL tests with Docker
- **AdventureWorks.Database** / **AdventureWorks.Tests** — the AdventureWorks schema of Microsoft, with [changes](src/Demo/AdventureWorks/README.md) where the original is a bad example

Use them as templates for structure, `settings.json`, and test setup.

---

## License and links

- **License:** [MIT](LICENSE)
- **Repository:** [github.com/zacoders/DbLive](https://github.com/zacoders/DbLive)
- **NuGet:** DbLive, DbLive.MSSQL, DbLive.PostgreSQL, DbLive.xunit.v3, DbLive.Testcontainers.MSSQL, DbLive.Testcontainers.PostgreSQL, DbLive.Templates
- **Releases:** [release notes](https://github.com/zacoders/DbLive/releases) with the upgrade steps for breaking changes; [versioning policy](docs/versioning.md)
