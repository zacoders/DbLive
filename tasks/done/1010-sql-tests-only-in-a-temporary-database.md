---
type: docs
priority: medium
created: 2026-12-28
closed: 2026-12-28
---
# Docs: SQL tests run only in a temporary database

## Release note
**Docs: run SQL tests only in a temporary database.** The docs no longer offer `builder.CreateTester().RunAllTestsAsync()` for a local or a QA database, as the notes of 2.0.0 did. A test is rolled back, but rows that the code commits stay there for good. An example on SQL Server is an error handler that rolls back and then writes a row to a log table. If you run the tests this way, use `DbLiveTestDatabase` instead: it creates a new database, deploys to it and drops it. See [Running the tests with code of your own](https://zacoders.github.io/DbLive/unit-testing/#running-the-tests-with-code-of-your-own). DbLive itself did not change, and `CreateTester()` works as before.

## Problem
Found while working on 1009.

A SQL test is rolled back, but in rare cases it leaves something in the database: code that commits the transaction of the test, or on SQL Server writes after a rollback (1009). An example of the second is an error handler that rolls back, writes a row to a log table and rethrows, as in older code: it leaves the row in every run, also when the test expects the error and passes. In a test database that is dropped after the run it does no lasting harm. In a database that stays, the rows stay for good.

What runs where today:

- `[SqlFact]`, `[SqlDeployFact]`, `DbLiveTestDatabase` and `DbLiveDeploymentTest` take a new database from the fixture builder. `MsSqlFixtureBuilder` and `PostgreSqlFixtureBuilder` do it on a local server too: they replace the database name of the connection string with a random one (`DbLive--<guid>`).
- `DbLiveBuilder.CreateTester()` gives a tester for the database of the connection string, whichever it is. The docs offer it for "a database that is already deployed, such as a local or a QA database", and do not say that a test can leave rows there for good.

## Where
- `docs/unit-testing/index.md:805`, "Testing a database that is already deployed"
- `docs/llms/running-tests.txt:65`, `:73`, `:165`
- `src/Demo/DemoMSSQL.Tests/LocalDeployTests.cs:37` and `:41`, `src/Demo/AdventureWorks/AdventureWorks.Tests/LocalDeployTests.cs:35`, `src/Demo/Demo.PostgreSQL.Chinook.Tests/LocalDeployTests.cs:34`: `RunAllTestsAsync` on a local database
- XML docs: `src/DbLive/DbLiveBuilder.cs:95` (`CreateTester`), `src/DbLive/Testing/IDbLiveTester.cs:5` and `RunAllTestsAsync`, `src/DbLive/Testing/DbLiveTester.cs:7` ("a CI step after the deployment")
- `docs/llms.txt:104` ("or against a deployed database"), `docs/llms/test-failures.txt:12`, `:13` and `:20`

## Fix
Decisions of the maintainer, 2026-12-28:

- SQL tests always run in a temporary database, and a database in which they ran is not kept. A real deployment does not run them, as today.
- `CreateTester()` stays in the public API: it is for those who run the tests with code of their own. Only the docs and the demo projects change, not the behavior.
- `dropDatabaseOnComplete: false` (`dropDatabaseOnDispose`) stays.
- Before 3.0.0, together with 1009.

What the docs say then:

- To run the tests with code of your own: create a new database, deploy to it, run the tests, drop it. No local or QA database that stays. Why: a test is rolled back, but code that commits leaves its rows.
- The example uses `DbLiveTestDatabase`, not `CreateTester()`: it does all these steps, and a builder has no public method that drops its database (`DropDbAsync` is in the internal `IDbLiveDA`). `CreateTester()` gets one sentence: with it, create and drop the database yourself. Decision of the maintainer, 2026-12-28.
- The section "Testing a database that is already deployed" gets another title and this example. `docs/features/project-id.md:46` links to its anchor.
- `dropDatabaseOnComplete: false` does not show the data of a failed test: its transaction is rolled back. What stays is the deployed database, with its objects and the rows of the migrations, to run the script of the test by hand. It helps only on a server of your own: Testcontainers removes a container when the test process ends, unless its resource reaper is turned off (`TESTCONTAINERS_RYUK_DISABLED=true`).

- [x] `LocalDeployTests` of the three demo projects deploy to a local database that stays (`DbLive_DemoMSSQL`) and run all SQL tests there, against the new rule. Take the calls of `RunAllTestsAsync` out of them, or leave them? Decision of the maintainer, 2026-12-28: take them out. The tests only deploy then.

## Docs to update
- `docs/llms.txt` (rule 12 and the line about `running-tests.txt`), `docs/llms/running-tests.txt` §8.2, `docs/llms/csharp-api.txt` §11, `docs/llms/deployment.txt:96`, `docs/llms/test-failures.txt` §17.2, `docs/llms/test-frameworks.txt` §13.2 (`dropDatabaseOnComplete`)
- `docs/unit-testing/index.md` ("Testing a database that is already deployed", "Code that rolls back the transaction", the fixture and `dropDatabaseOnComplete`), `docs/features/project-id.md`, `docs/deployment/index.md` ("Tests and production")

## Done when
- [x] The docs nowhere offer to run SQL tests in a database that stays, and say why
- [x] The docs say what `dropDatabaseOnComplete: false` leaves and what it does not
- [x] The XML docs of `CreateTester` and `IDbLiveTester` say the same
- [x] `LocalDeployTests` of the demo projects do not run the SQL tests, and the projects build
- [x] `mkdocs build --strict` passes

## Notes
- 2026-12-28: the ready-made fixture builders log nothing, so with them alone `RunAllTestsAsync` throws `UnitTestsFailedException` with the names of the failed tests and not why they failed (verified). So the example has a small fixture builder that adds `LogToConsole()`.
- 2026-12-28, verified on SQL Server 2025 with a console app that has the code of the example: the log says why a test failed, and no database is left after a failed test.
- 2026-12-28, verified on SQL Server 2025 in a database that stays, with `CreateTester()`: a test that expects the error of a procedure with the handler `rollback; insert into dbo.ErrorLog ...; throw` passes in every run, and the log table has 1 row after the first run and 2 after the second.
- 2026-12-28, verified on SQL Server 2025: with `dropDatabaseOnDispose: false` the database has the procedure and the row of the migration after the run, and not the row that a failed test inserted.
- 2026-12-28, maintainer: an error handler that writes a log to the database is code of the past, the application writes the log. So the docs do not call it usual.

## Result
- Docs and reference: SQL tests run only in a temporary database, and why. The section "Testing a database that is already deployed" is now "Running the tests with code of your own", with `DbLiveTestDatabase` in the example. `CreateTester()` has one paragraph. The sentences that a failed `RunAllTestsAsync` leaves the release deployed are gone: they described tests in a database that stays.
- The docs of the fixture say what `dropDatabaseOnComplete: false` leaves.
- XML docs of `CreateTester`, `IDbLiveTester` and `RunAllTestsAsync`. The behavior and the public API did not change.
- `LocalDeployTests` of the three demo projects only deploy.

Tests: the solution builds without warnings in Release, `mkdocs build --strict` passes, and all test projects pass (`Category!=LocalOnly`, 1818 tests in 8 projects). The `LocalDeployTests` were built and not run: they need a local server.
