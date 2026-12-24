---
type: feature
priority: medium
created: 2026-12-24
---
# C# tests cannot connect to the test database

## Problem
The test database of a test class is deployed and ready, but its connection string is not public: `DbLiveTestDatabase` and `DbLiveTestFixture` give only `Tester`, and `DbLiveBuilder` has no member that returns it (`PublicAPI.Shipped.txt`). With the container builders the user does not know the address of the server or the name of the database at all.

Two kinds of tests need it, and a SQL test cannot replace either:
- the data access code of the application against the deployed procedures: parameter names, column names and types as C# reads them;
- two sessions at once: two workers that take a job from one queue, two inserts of the same key. A SQL test is one session in one transaction.

Today the user writes an `IDbLiveFixtureBuilder` that starts the container and keeps the connection string.

## Fix
A read-only `ConnectionString` on `DbLiveTestDatabase`, and on `DbLiveTestFixture` of `DbLive.xunit` and `DbLive.xunit.v3`, which takes it from there. It is the string that the fixture builder gave to `SetDbConnection`, with the name of the new database.

`DbLiveTestFixture.ConnectionString` before `InitializeAsync` throws, as `Tester` does.

The docs say what differs from a SQL test:
- Nothing rolls the test back. What a C# test commits stays in the database of its test class, and the SQL tests of that class see it: give the C# tests a test class of their own, so a database of their own.
- SQL Server: a connection with the same connection string can come from the pool at the isolation level of the last SQL test, `Serializable` by default (`docs/llms-full.txt` §8.2, "On SQL Server, C# tests in the same process"). A test class without SQL tests avoids most of it; check what the deployment itself leaves in the pool. DbLive does not change the user's connection string for this.

## Where
- `src/DbLive/Testing/DbLiveTestDatabase.cs`, `src/DbLive/Common/IDbLiveDbConnection.cs` (internal, has the string)
- `src/DbLive.xunit/SqlTest/DbLiveTestFixture.cs`, `src/DbLive.xunit.v3/SqlTest/DbLiveTestFixture.cs`
- `PublicAPI.Unshipped.txt` of the three packages

## Docs to update
- `docs/llms-full.txt` §8.2, §11.6, §13.2, §13.4
- `docs/unit-testing/index.md` (a section about C# tests against the test database)

## Done when
- [ ] `ConnectionString` on the three types, with tests
- [ ] A demo test on each engine that calls a procedure from C# through it
- [ ] Docs updated, with an example of a test with two sessions

## Notes
- 2026-12-24: found while an agent went through the testing features as a user (chat with the maintainer). The maintainer agreed to add the task.
