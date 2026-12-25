---
type: bug
priority: medium
created: 2026-12-26
---
# PostgreSQL: a test database that is dropped and deployed again in one process fails with 57P01

## Problem
Found by a code review of the branch before 3.0.0. The release note of 0099-21 says "Nothing to change on upgrade", and here that is wrong.

The docs of 2.0.0 have a recipe for tests without xUnit (`docs/llms-full.txt` §8.2, `docs/unit-testing/index.md`): drop the database with a fixed name, clear its connection pool, deploy, run the tests. On PostgreSQL:

```csharp
// on the database postgres: drop database if exists mydb_tests with (force);
NpgsqlConnection.ClearPool(new NpgsqlConnection(connectionString));
```

Since 0099-21 DbLive adds `Include Error Detail=true` to the connection string, so its connections are in another pool, which this `ClearPool` does not reach. `with (force)` ended their sessions, and the next deployment takes a dead one from the pool.

Verified on `postgres:19`, the recipe three times in one process: 2.0.0 passes all three runs. On this branch the second run fails with `PostgresException: 57P01: terminating connection due to administrator command`.

The docs of this branch no longer have the recipe (0099-06-01 gives every run a database with a random name), but projects that copied it upgrade to 3.0.0.

## Where
- `src/DbLive.PostgreSQL/PostgreSqlDA.cs:825`: `CreateDBAsync`
- `src/DbLive.PostgreSQL/PostgreSqlDA.cs:869`: `CheckDatabaseExistsAsync`
- `src/DbLive.PostgreSQL/PostgreSqlDA.cs:119`: `WithErrorDetail`

## Fix
- [ ] DbLive clears its own pool, `NpgsqlConnection.ClearPool(new NpgsqlConnection(ConnectionString))`, when `CreateDBAsync` has created the database: no connection of the pool can be alive then. Verified with Npgsql 10.0.1, without DbLive: with that call the second run connects.
- [ ] Clear it at the start of every deployment and of `RunAllTestsAsync` instead? The first way does not help a user who runs `create database` too, between the drop and the deployment; with 2.0.0 that worked with the same `ClearPool`. The price is one new session for each call. `ClearPool` closes only idle connections at once, the ones in use when they are returned.

If neither is done, the note of `done/0099-21-postgresql-error-detail-redacted.md` has to say what to do instead of "Nothing to change on upgrade": set `Include Error Detail=true` in the connection string, then DbLive uses it as it is and `ClearPool` reaches the pool. That task then needs `breaking: true`.

## Docs to update
- `docs/llms-full.txt` §11.1 (`SetDbConnection`, the pool of DbLive's connections on PostgreSQL)

## Done when
- [ ] The recipe of 2.0.0 passes twice in one process on PostgreSQL, with a test
- [ ] The note of 0099-21 is right: "Nothing to change on upgrade" is true, or it says what to do
- [ ] Docs updated

## Notes
- The risk was known: 0096-155 and 0096-182 decided not to rewrite the connection string on SQL Server, also because `ClearPool` with the string of the user would not reach the pool of DbLive. 0099-21 does rewrite it on PostgreSQL, and does not mention this case.
- SQL Server is not affected: DbLive passes the connection string there as it is.
- With the fix the release note is `None.`: the regression was never released.
