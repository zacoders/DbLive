---
type: bug
priority: medium
created: 2026-12-26
closed: 2026-12-27
---
# PostgreSQL: a test database that is dropped and deployed again in one process fails with 57P01

## Release note
None. The regression was never released. What changes from 2.0.0 is in the notes of 0099-17-02 and 0099-21.

The fix replaces two changes of this branch: the connection string that DbLive rewrites (0099-21), and the connection without the pool for each transaction (0099-17-02).

## Problem
Found by a code review of the branch before 3.0.0.

**1. The recipe of the 2.0.0 docs fails on its second run.** The docs of 2.0.0 have a recipe for tests without xUnit (`docs/llms-full.txt` §8.2, `docs/unit-testing/index.md`): drop the database with a fixed name, clear its connection pool, deploy, run the tests. On PostgreSQL:

```csharp
// on the database postgres: drop database if exists mydb_tests with (force);
NpgsqlConnection.ClearPool(new NpgsqlConnection(connectionString));
```

Since 0099-21 DbLive adds `Include Error Detail=true` to the connection string, so its connections are in another pool, which this `ClearPool` does not reach. `with (force)` ended their sessions, and the next deployment takes a dead one from the pool: `57P01: terminating connection due to administrator command`. The docs of this branch no longer have the recipe (0099-06-01 gives every run a database with a random name), but projects that copied it upgrade to 3.0.0.

Verified on `postgres:19`, three runs in one process, with Npgsql 10.0.1; this branch also with 11.0.0, the same result:

| Scenario | 2.0.0 | This branch |
| --- | --- | --- |
| The recipe | passes | the second run fails |
| The user also runs `create database` before `ClearPool` | passes | the second run fails |
| Drop, `ClearPool`, then `RunAllTestsAsync` without a deployment | `DatabaseNotFoundException` | `57P01` |
| No `ClearPool`; also when DbLive itself drops the database | the second run fails | the second and the third fail |

**2. Each transaction takes a new session of the server.** 0099-17-02 opens the connections of a transaction with `Pooling=false`. It is correct, but slow. Measured on a local server, a transaction of five calls:

| | Npgsql 10.0.1 | Npgsql 11.0.0 |
| --- | --- | --- |
| `Pooling=false` (this branch) | 12.5 ms | 8.9 ms |
| Pooled, opened and closed for each call (2.0.0) | 3.5 ms | 3.6 ms, but broken (0099-17-02) |
| One open connection (the fix) | 3.4 ms | 3.4 ms |

**3. The note of 0099-17-02 says "Nothing to change on upgrade", and that is wrong.** With 2.0.0 and Npgsql 10 the session of a committed transaction goes back to the pool without a reset, although the docs of 2.0.0 (§10) say it is reset. Verified with DbLive 2.0.0, `"TransactionWrapLevel": "Migration"`, `001` with `create schema s; set search_path = s;` and `002` with `create table t2 (id int);`: the table is in `s`, in 5 of 5 deployments. On this branch it is in `public`, and so it is with the fix below.

## Where
- `src/DbLive.PostgreSQL/PostgreSqlDA.cs`: `ConnectionString`, `WithErrorDetail`, `TransactionConnectionString`, `CreateConnection` (24 callers), `IsTransactionUsableAsync`, `OnDeployedAsync`
- `src/DbLive/Common/Transactions.cs:19`, `src/DbLive/Deployers/Testing/UnitTestItemRunner.cs:55`: the only two places that open a `TransactionScope`
- `src/DbLive/Adapter/IDbLiveDA.cs`, `src/DbLive.MSSQL/MsSqlDA.cs`: the new method
- `src/DbLive.PostgreSQL/PostgreSqlFixtureBuilder.cs`

## Fix
Decided by the maintainer on 2026-12-27: variant A. The variants not taken are in the Notes. A prototype of it passed (Notes).

**One open connection for a transaction**
- [x] The first call in a transaction opens a connection, and `PostgreSqlConnections` (a new class behind `PostgreSqlDA`) keeps it by `Transaction.Current` (a `ConcurrentDictionary`: SQL tests run in parallel, each in its own transaction). The next calls of the transaction use it and do not close it. Without a transaction each call opens and closes its own connection, as now.
- [x] `IDbLiveDA.OnTransactionEnded(Transaction)` closes it, which gives it back to the pool with the usual reset; on SQL Server it does nothing. `TransactionRunner` and `UnitTestItemRunner` call it **after** the scope is disposed, also after an error, and not when the scope joined a transaction that was there before.
- [x] An error of that close is not thrown: the transaction is over, and the error would hide the one of the script or fail a committed deployment.
- [x] A transaction that is no longer active (its timeout) fails the next call with `TransactionAbortedException`: on the open connection the command would run outside the transaction.
- [x] A broken connection is never opened again in the transaction: that would be another session. `IsTransactionUsableAsync` returns `false`, every other call fails. Dapper opens a closed connection by itself, so check the state before the connection is given out.
- [x] `TransactionConnectionString` is removed.

**The connection string of the user as it is**
- [x] DbLive connects with the string it was given, as on SQL Server: one pool for DbLive and the user. `OnDeployedAsync` reloads the types for this one string.
- [x] `PostgreSqlFixtureBuilder`, and with it `PostgreSqlContainerFixtureBuilder`, adds `Include Error Detail=true` to the string of the test database, unless the string sets the option. So SQL tests and the deployment test show the detail as now, and `ConnectionString` of the test database is still the string that DbLive uses.
- [x] A deployment shows the detail only when the connection string has the option. This replaces the decision of 2026-12-25 in 0099-21 (on by default). Without it Npgsql writes into the error how to turn it on.
- [x] `Include Error Detail=true` in the connection strings of the examples: `docs/gettingstarted.md:158`, `src/DbLive.PostgreSQL/README.md:13`, `src/DbLive.Templates/templates/dblive/MyDb/Program.cs:13`.

**Notes of closed tasks**
- [x] 0099-17-02: the last paragraph of the note (no pool) goes. The note says that a `SET` or a temporary table of a migration no longer reaches the next migration, and what to do.
- [x] 0099-21: the detail is on in the fixtures; for a deployment the user adds the option. The paragraph about the separate pool goes.
- [x] In both, a line in `## Notes` that 0099-24 replaced the way it was done.
- [x] `breaking: true` for 0099-17-02? A migration that relied on the `search_path` of the one before it creates its objects in another schema in a new database. Yes (maintainer, 2026-12-27).
- [x] What does the note of 0099-17-02 tell such a project to do? A migration that is already applied cannot be edited without `RepairMigrationChecksums`. Maintainer, 2026-12-27: both ways, `Search Path=s` in the connection string when all objects are in one schema, otherwise `set search_path = s;` in every file that needs it and one deployment with `RepairMigrationChecksums = true`. What works is in the Notes.

## Docs to update
- `docs/llms-full.txt` §10 ("Session state between scripts"), §11.1 (`SetDbConnection`: the pool, the connections of a transaction, the types), §11.2 (the detail), §16 (the row about the connection pool)
- `docs/deployment/index.md` ("A deployer": pooling, the detail, the warning about the process of the application, the note about types)
- `docs/unit-testing/index.md` ("What a failed test shows"): with a fixture builder of your own the detail needs the option
- Comments that describe the old way: `ConnectionStringSettingsTests`, `SessionStateTests`, `ErrorDetailTests`, `CheckConnectionString` and `ExecuteInTransactionAsync` in `PostgreSqlDA`

## Done when
- [x] The recipe of 2.0.0 passes twice in one process, with a new `DbLiveBuilder` for each run and with one for all, with a test
- [x] A deployment and the SQL tests pass with `Maximum Pool Size=1`, with `Migration` and with `Deployment`: one connection at a time, and it goes back to the pool after each transaction, with a test
- [x] A `SET` of a migration does not reach the next migration with `Migration`, with a test
- [x] `OnTransactionEnded` is called once, after the scope, also after an error, and not for a joined transaction, with unit tests
- [x] The string of `PostgreSqlFixtureBuilder` has the option, and an `Include Error Detail=false` stays, with a unit test
- [x] `DbLive.PostgreSQL.Tests` passes with Npgsql 10.0.1 and 11.0.0, the solution with the SQL Server tests
- [x] The notes of 0099-17-02 and 0099-21 are right (check the preview)
- [x] Docs updated

## Notes
- **The prototype** (2026-12-26, outside the repository): 151 of 154 tests of `DbLive.PostgreSQL.Tests` pass, with Npgsql 10.0.1 and with 11.0.0. The recipe and the user's own `create database` pass three times, also with one `DbLiveBuilder` for all runs. The SQL Server tests were not run. The three tests that fail expect what the fix changes:
  - `ErrorDetailTests.Failed_migration_names_the_objects_that_depend_on_the_dropped_table` and `Failed_sql_test_has_the_detail_and_the_hint`: their connection string needs the option now.
  - `SessionStateTests.Session_of_a_transaction_does_not_go_to_the_pool`: with `No Reset On Close=true` of the user a `SET` stays in the pool again, as in 2.0.0. The docs already say to leave that setting out. Remove the test.
- Other tests to change: `ItemTransactionSettingsTests.Isolation_level_does_not_stay_on_the_pooled_connection` no longer needs `IncludeErrorDetail`, `PostgreSqlDAMessageTests` calls `WithErrorDetail`, `TransactionRunnerTests` creates the runner without `IDbLiveDA`. `CodeRetryInDeploymentTransactionTests` and `PgSqlDeployerTests` open a `TransactionScope` themselves, so nothing closes their connection.
- **Why the close is after the scope, not in `Transaction.TransactionCompleted`** (read in the code of Npgsql and .NET, not run): at a commit the event comes while Npgsql still has the connection in the transaction. A connection closed then goes back to the pool without a reset on Npgsql 10. This is also the leak of problem 3.
- When a transaction times out, Npgsql can still be rolling back on another thread when DbLive closes the connection. 2.0.0 closed it at the same moment; Npgsql catches the errors of that rollback (read in the code), and `TransactionTimeoutTests` pass with the prototype.
- **Not taken:**
  - Variant B, an `NpgsqlDataSource` of DbLive's own with `Include Error Detail=true`. The detail would be on in every deployment. But `ClearPool` of the user does not reach its pool: with one `DbLiveBuilder` for all runs the recipe still fails with `57P01` (verified). A builder without `Dispose` keeps its sessions: 6 after five deployments, 1 with variant A (verified).
  - To keep the rewritten string and clear both pools at the start of each deployment. All scenarios pass, also without `ClearPool` of the user (verified), but the two pools and the slow transactions stay.
  - To wait for Npgsql. Version 11 breaks the rollback to a savepoint after a close in a failed transaction (npgsql/npgsql#6766, open on 2026-12-26). Its fix (npgsql/npgsql#6778) does not bring back the `SET` that is lost at a close.
  - To read the detail without the option: Npgsql replaces its text while it reads the error, and takes the option from the connection string only (read in the code of 11.0.0).
- 0099-17-02 did not take one open connection, because every call in the transaction must then use it: a second connection gets another session, and the commit fails with `55000: prepared transactions are disabled`. That holds. All calls already go through `CreateConnection`, so one method gives out the connection; new code in `PostgreSqlDA` must use it too.
- Without `ClearPool` the second run fails as in 2.0.0, also when DbLive itself dropped a database with a fixed name. Not a regression, not part of this task.
- 0096-155 and 0096-182 decided not to rewrite the connection string on SQL Server, also because `ClearPool` with the string of the user would not reach the pool of DbLive. With the fix both providers do the same.
- 2026-12-27, verified with Npgsql 10.0.1 and 11.0.0, `Migration`, a new database, `001` with `set search_path = s;`, `002` with `create table t2`, a view in `Code`:

  | What the project does | `t2` | The view |
  | --- | --- | --- |
  | Nothing | `public` | `public` |
  | `Search Path=s` in the connection string | `s` | `s` |
  | `alter database ... set search_path = s` before the deployment | `s` | `s` |
  | The same `alter database` in `001` | `public` | `public` |
  | `set search_path = s;` in `001` and `002` | `s` | `public` |

  The `alter database` in a migration works for new sessions only, and the pooled ones began before it.
- 2026-12-27, verified: without `ClearPool` of the user the second run fails with `57P01`, as in 2.0.0.

## Result
- `PostgreSqlConnections` (new) gives out every connection of `PostgreSqlDA` but the ones to the database `postgres` and the one of the deployment lock: one open connection for a transaction, a new one for each call without a transaction, always with the connection string of the user. A call in a transaction that is no longer active fails with `TransactionAbortedException`, one on a broken connection with `InvalidOperationException`.
- `IDbLiveDA.OnTransactionEnded(Transaction)` closes the connection of the transaction. `TransactionRunner` and `UnitTestItemRunner` call it after the scope.
- `Include Error Detail=true` comes from `PostgreSqlFixtureBuilder`, and is in the connection strings of the examples.
- Tests: `RecreatedDatabaseTests` (3) and `TransactionConnectionTests` (5) are new, with one new test in `SessionStateTests`, five in `TransactionRunnerTests`, two in `UnitTestItemRunnerTests` (3 cases) and one in `FixtureBuilderTests` (4 cases, instead of the one of `PostgreSqlDAMessageTests`). Before the fix all three `RecreatedDatabaseTests` failed. `SessionStateTests.Session_of_a_transaction_does_not_go_to_the_pool` is removed.
- Runs: `DbLive.PostgreSQL.Tests` (162) with Npgsql 10.0.1 and 11.0.0, `DbLive.Tests` (958), `DbLive.MSSQL.Tests` (274), `DbLive.xunit.v3.Tests` (25), the tests of the demos, all without `LocalOnly`; `package-tests.cs` and `mkdocs build --strict`.
