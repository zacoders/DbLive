---
type: docs
priority: medium
created: 2026-12-28
---
# Docs: SQL tests run only in a temporary database

## Problem
Found while working on 1009.

A SQL test is rolled back, but in rare cases it leaves something in the database: code that commits the transaction of the test, or on SQL Server commits another one after a rollback (1009). In a test database that is dropped after the run it does no lasting harm. In a database that stays, the rows stay for good.

What runs where today:

- `[SqlFact]`, `[SqlDeployFact]`, `DbLiveTestDatabase` and `DbLiveDeploymentTest` take a new database from the fixture builder. `MsSqlFixtureBuilder` and `PostgreSqlFixtureBuilder` do it on a local server too: they replace the database name of the connection string with a random one (`DbLive--<guid>`).
- `DbLiveBuilder.CreateTester()` gives a tester for the database of the connection string, whichever it is. The docs offer it for "a database that is already deployed, such as a local or a QA database", and do not say that a test can leave rows there for good.

## Where
- `docs/unit-testing/index.md:805`, "Testing a database that is already deployed"
- `docs/llms/running-tests.txt:65`, `:73`, `:165`
- `src/Demo/DemoMSSQL.Tests/LocalDeployTests.cs:37` and `:41`, `src/Demo/AdventureWorks/AdventureWorks.Tests/LocalDeployTests.cs:35`, `src/Demo/Demo.PostgreSQL.Chinook.Tests/LocalDeployTests.cs:34`: `RunAllTestsAsync` on a local database
- XML docs: `src/DbLive/DbLiveBuilder.cs:95` (`CreateTester`), `src/DbLive/Testing/IDbLiveTester.cs:5` and `RunAllTestsAsync`

## Fix
Decisions of the maintainer, 2026-12-28:

- SQL tests always run in a temporary database, and a database in which they ran is not kept. A real deployment does not run them, as today.
- `CreateTester()` stays in the public API: it is for those who run the tests with code of their own. Only the docs and the demo projects change, not the behavior.
- `dropDatabaseOnComplete: false` (`dropDatabaseOnDispose`) stays.
- Before 3.0.0, together with 1009.

What the docs say then:

- `CreateTester()` is for running the tests with code of your own: create a new database, deploy to it, run the tests, drop it. No local or QA database that stays. Why: a test is rolled back, but code that commits leaves its rows.
- The section "Testing a database that is already deployed" gets another title and this example. `docs/features/project-id.md:46` links to its anchor.
- `dropDatabaseOnComplete: false` does not show the data of a failed test: its transaction is rolled back. What stays is the deployed database, with its objects and the rows of the migrations, to run the script of the test by hand. It helps only on a server of your own: the containers are gone after the run.

- [x] `LocalDeployTests` of the three demo projects deploy to a local database that stays (`DbLive_DemoMSSQL`) and run all SQL tests there, against the new rule. Take the calls of `RunAllTestsAsync` out of them, or leave them? Decision of the maintainer, 2026-12-28: take them out. The tests only deploy then.

## Docs to update
- `docs/llms.txt` (rule 12), `docs/llms/running-tests.txt` §8.2, `docs/llms/csharp-api.txt` §11, `docs/llms/deployment.txt:96`
- `docs/unit-testing/index.md` ("Testing a database that is already deployed", "Code that rolls back the transaction", the fixture and `dropDatabaseOnComplete`), `docs/features/project-id.md`

## Done when
- [ ] The docs nowhere offer to run SQL tests in a database that stays, and say why
- [ ] The docs say what `dropDatabaseOnComplete: false` leaves and what it does not
- [ ] The XML docs of `CreateTester` and `IDbLiveTester` say the same
- [ ] `LocalDeployTests` of the demo projects do not run the SQL tests, and the projects build
- [ ] `mkdocs build --strict` passes
