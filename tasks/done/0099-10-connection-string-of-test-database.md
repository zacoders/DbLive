---
type: feature
priority: medium
created: 2026-12-24
closed: 2026-12-25
---
# C# tests cannot connect to the test database

## Release note
C# tests can connect to the test database: `ConnectionString` of `DbLiveTestFixture` (`DbLive.xunit.v3`), and of `DbLiveTestDatabase` for another test framework. Use it for what a SQL test cannot check: the data access code of your application against the deployed procedures, and two sessions at the same time, such as two workers on one queue. Put these tests in a test class of their own with the same fixture type, so that it gets a database of its own: nothing rolls a C# test back.

If you wrote an `IDbLiveFixtureBuilder` only to keep the connection string, you can replace it with a ready-made one. An example with two sessions, and what to know about the isolation level on SQL Server: https://zacoders.github.io/DbLive/unit-testing/#c-tests-on-the-test-database

## Problem
The test database of a test class is deployed and ready, but its connection string is not public: `DbLiveTestDatabase` and `DbLiveTestFixture` give only `Tester`, and `DbLiveBuilder` has no member that returns it (`PublicAPI.Shipped.txt`). With the container builders the user does not know the address of the server or the name of the database at all.

Two kinds of tests need it, and a SQL test cannot replace either:
- the data access code of the application against the deployed procedures: parameter names, column names and types as C# reads them;
- two sessions at once: two workers that take a job from one queue, two inserts of the same key. A SQL test is one session in one transaction.

Today the user writes an `IDbLiveFixtureBuilder` that starts the container and keeps the connection string.

## Fix
A read-only `ConnectionString` on `DbLiveTestDatabase`, and on `DbLiveTestFixture` of `DbLive.xunit.v3`, which takes it from there. It is the string that the fixture builder gave to `SetDbConnection`, with the name of the new database.

`DbLiveTestFixture.ConnectionString` before `InitializeAsync` throws, as `Tester` does.

The docs say what differs from a SQL test:
- Nothing rolls the test back. What a C# test commits stays in the database of its test class, and the SQL tests of that class see it: give the C# tests a test class of their own, so a database of their own.
- SQL Server: a connection with the same connection string can come from the pool at the isolation level of the last SQL test, `Serializable` by default (`docs/llms-full.txt` §8.2, "On SQL Server, C# tests in the same process"). A test class without SQL tests avoids most of it; check what the deployment itself leaves in the pool. DbLive does not change the user's connection string for this.

## Where
- `src/DbLive/Testing/DbLiveTestDatabase.cs`, `src/DbLive/Common/IDbLiveDbConnection.cs` (internal, has the string)
- `src/DbLive.xunit.v3/SqlTest/DbLiveTestFixture.cs`
- `PublicAPI.Shipped.txt` of the two packages

## Docs to update
- `docs/llms-full.txt` §8.2, §11.6, §13.2
- `docs/unit-testing/index.md` (a section about C# tests against the test database)
- `docs/llms-full.txt` §11.1, §11.2 and `docs/deployment/index.md` ("A deployer"): `BeginTransaction()` on a pooled connection (Notes)
- the READMEs of `DbLive` and `DbLive.xunit.v3`

## Done when
- [x] `ConnectionString` on the two types, with tests
- [x] A demo test on each engine that calls a procedure from C# through it
- [x] Docs updated, with an example of a test with two sessions
- [x] Checked what a deployment leaves in the connection pool on SQL Server

## Notes
- 2026-12-24: found while an agent went through the testing features as a user (chat with the maintainer). The maintainer agreed to add the task.
- 2026-12-25: `DbLive.xunit` is out of this task, 0099-15 removes it.
- 2026-12-25: the maintainer chose the property on both types (chat). Not taken: a public property on `DbLiveBuilder`, because the fixture does not give its builder to the test; a method that returns an open connection, because the code of an application takes a connection string; only a recipe in the docs, because every user would write the start of the container again.
- **What a deployment leaves in the pool** (verified on SQL Server 2025 with SqlClient 6.1.8): its connections are at the `TransactionIsolationLevel` of the project, `ReadCommitted` by default, with every `TransactionWrapLevel`. The `Serializable` of the self-deployment does not stay. An AfterDeploy script with `set transaction isolation level serializable` leaves its connection at that level. A new connection is at `READ COMMITTED`: with `"TransactionIsolationLevel": "Serializable"` and one code file, the first connection of a test was at `Serializable` and the second at `READ COMMITTED`. So the docs give such a project another `Application Name` for the C# tests (verified: both at `READ COMMITTED`).
- The procedure of the example with two sessions fails at `Serializable` with Msg 650, and without `readpast` with the command timeout (verified).
- `SqlConnection.BeginTransaction()` and `BeginTransactionAsync()` without a level set `READ COMMITTED` on a connection that was at `Serializable`, and it stays there after the transaction (verified). The docs said since 0096-148 that such a transaction runs at `Serializable`; corrected: that holds for statements outside a transaction and for `begin transaction` in T-SQL.
- Found on the way: `0099-10-01-demo-change-quantity-loses-update.md`.

## Result
- `DbLiveTestDatabase.ConnectionString` is the string of `SetDbConnection`, read before the deployment, so it stays readable after `DisposeAsync`. `DbLiveTestFixture.ConnectionString` takes it from there and throws before `InitializeAsync` with the message of `Tester`.
- Tests: unit tests of both types; `TestDatabaseTests` on both engines connects with the string and runs the example with two sessions of the docs, on SQL Server also the isolation level after the deployment.
- Demo: `OrderProceduresTests` (`DemoMSSQL.Tests`) and `InvoiceProceduresTests` (`Demo.PostgreSQL.Chinook.Tests`), each in a test class of its own.
- Docs: "C# tests on the test database" in `docs/unit-testing/index.md` and in §8.2 of `docs/llms-full.txt`.
