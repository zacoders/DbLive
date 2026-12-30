# DbLive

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

One DbLive project per database: the applications are its clients, and a release does not stop them. The model is optional: you can use DbLive as an ordinary migration tool and adopt the rest later. See [Database as a Service](database-as-service.md).

The SQL lives in a .NET project, is reviewed like any other code, and is deployed by a few lines of C#:

```csharp
IDbLive deployer = new DbLiveBuilder()
    .LogToConsole()
    .SqlServer()                                  // or .PostgreSQL()
    .SetDbConnection(connectionString)
    .SetProject(Assembly.GetExecutingAssembly())
    .CreateDeployer();

await deployer.DeployAsync(DeployParameters.Default);
```

## What you get

| Area | What DbLive does |
|------|------------------|
| **Migrations** | Applies versioned scripts once per database, in order. Each version can have a **breaking** script for the contract phase. |
| **Code** | Deploys procedures, functions, views and triggers from one file per object, and re-runs a file only when it changes. |
| **SQL tests** | Runs `.sql` tests in transactions that are always rolled back, as ordinary xUnit tests in Visual Studio and CI, against a temporary database built from your scripts (in Docker or on a local server). A migration that moves data is [tested on rows prepared for it](unit-testing/migration-tests.md). |
| **Zero downtime** | Destructive changes run in a separate **breaking** deployment, after the old application version is gone. |
| **Rollback** | A release is rolled back by rolling back the application: before its breaking phase the database serves both versions. DbLive does not roll back a database; an older build deployed by mistake fails with `DatabaseAheadOfProjectException` and changes nothing. See [Roll back a release](deployment/migrations.md#roll-back-a-release). |
| **Safety** | A deployment stops before any of your scripts runs when an older build is deployed by mistake, an applied migration was edited (checksums, `Strict` by default) or the database belongs to another project (`ProjectId`). Breaking changes run only in a separate breaking deployment, and a deployment never runs SQL tests. |

## Where to start

- **[Getting Started](gettingstarted.md)**: create a solution with SQL tests in one command (`dotnet new dblive`), or set up a project by hand: add a migration, run the first deployment.
- **[Without .NET: the Docker image](docker.md)**: deploy and test a folder of scripts from a project in Python, Go or any other language, without C# and the .NET SDK.
- **[Add DbLive to an existing database](existing-database.md)**: turn the schema of a production database into a project, without changing its tables.
- **[Add a stored procedure and a unit test](unit-testing/stored-proc-and-unit-test.md)**: continue the tutorial with code and tests.
- **[Database as a Service](database-as-service.md)**: the idea behind DbLive, and the ways to use it, from classic migrations to an independently released database.
- **[Zero-Downtime Deployment](deployment/zero-downtime.md)**: the release runbook for 24/7 systems.

## Documentation map

| Section | Contents |
|---------|----------|
| [Project](project/index.md) | Project setup, [folder structure and file naming](project/structure.md), [`settings.json`](project/configuration.md) |
| [Deployment](deployment/index.md) | Pipeline and `DeployParameters`, [migrations](deployment/migrations.md), [code](deployment/code.md), [breaking changes](deployment/breaking-changes.md) |
| [Unit Testing](unit-testing/index.md) | Test files, assertions, `setup.test.sql`, xUnit integration, [migration tests](unit-testing/migration-tests.md), [deployment tests](unit-testing/deployment-tests.md) |
| [Features](features/index.md) | ProjectId, checksums and other features |
| [Examples](examples/index.md) | Demo projects and walkthroughs |
| [For AI agents](ai-agents.md) | `llms.txt`, the reference for coding assistants |

## Packages

| Package | Purpose |
|---------|---------|
| `DbLive` | Core engine (installed automatically with a provider package) |
| `DbLive.MSSQL` | SQL Server and Azure SQL provider |
| `DbLive.PostgreSQL` | PostgreSQL provider |
| `DbLive.xunit.v3` | SQL tests as xUnit v3 tests, deployment tests |
| `DbLive.Testcontainers.MSSQL` | Test database: SQL Server in Docker, for the SQL tests |
| `DbLive.Testcontainers.PostgreSQL` | Test database: PostgreSQL in Docker, for the SQL tests |
| `DbLive.Templates` | `dotnet new dblive`: a new solution with the SQL project, the deployer and the test project |

The Docker image `ghcr.io/zacoders/dblive` has the commands `deploy` and `test` for a project [without .NET](docker.md).

Source code and issues: [github.com/zacoders/DbLive](https://github.com/zacoders/DbLive).

## Requirements

- .NET 10 or later for the SQL project, its deployer and the test project, or only Docker with the [Docker image](docker.md). An application that only calls the database can be in any language.
- SQL Server 2016 SP1 or later, Azure SQL Database or Azure SQL Managed Instance.
- PostgreSQL 13 or later. `DbLive.PostgreSQL` works with Npgsql 10 (10.0.1 or later) and Npgsql 11.

DbLive reads the ID of the transaction before and after every script that runs in a transaction, to find a script that ended it: with `current_transaction_id()` on SQL Server (2016) and `pg_current_xact_id()` on PostgreSQL (13). Code files use `create or alter`, which came in SQL Server 2016 SP1. On an older server the first deployment fails; PostgreSQL 12 and older with `42883: function pg_current_xact_id() does not exist`. A release that raises a minimum version is a major one ([versioning policy](versioning.md)).

Every merge to `main` is published to NuGet. Breaking changes come only in a major version, with the upgrade steps in the [release notes](https://github.com/zacoders/DbLive/releases); see the [versioning policy](versioning.md). License: [MIT](https://github.com/zacoders/DbLive/blob/main/LICENSE).
