---
type: bug
priority: low
created: 2026-12-28
closed: 2026-12-29
---
# SQL Server: a test that cannot go back from `execute as` fails the tests that run next to it

## Release note
None. The cleared pool came with 1011, which is not released yet.

## Problem
Found by the code review of 2026-12-28, in the change of 1011. Reproduced by the review on SQL Server 2022: three correct tests failed.

When a script leaves another user and `revert` cannot go back from it, `RevertUserAsync` calls `SqlConnection.ClearPool`. That also drops the sessions that the transactions of other running tests keep in the same pool. The next connection of such a test gets a new session instead of the session of its transaction, and the test fails:

```text
Implicit distributed transactions have not been enabled. ...
```

It needs two tests at the same time:
- **Test A** runs `execute as user = 'U1' with no revert`, or `use` after `execute as`. It can be a test that passes, because it expects an error (`expect`).
- **Test B**, a correct one, has a `setup.test.sql`: the setup file and the test are two connections in one transaction, and the pool is cleared before the second one opens.

| Tests run by | What the user sees |
|---|---|
| `RunAllTestsAsync` or `[SqlDeployFact]`, `NumberOfThreadsForTestsRun` above 1 | B runs again alone and passes. The log has a warning with an error that does not name A, and the run takes longer |
| A test framework that calls `RunTestAsync` in parallel on one database (`MethodLevel` of MSTest) | B fails: there is no second run |
| `[SqlFact]`, or one thread (the default) | Nothing: no test runs next to another one |

Both statements are rare in a test, and tests run one at a time by default, so the priority is low.

## Where
- `src/DbLive.MSSQL/MsSqlDA.cs`, `RevertUserAsync`: `SqlConnection.ClearPool`

A deployment is not affected (read in the code): files run in parallel only without a deployment transaction, and each file then has its transaction on one connection.

## Fix
Decision of the maintainer, 2026-12-29: end only the session that cannot go back, not the whole pool.

SQL Server kills such a session at its reset, which SqlClient asks for when it takes the session from the pool. So DbLive runs the reset itself, `sp_reset_connection` as a stored procedure, on the connection of the script: the connection breaks (Msg 596), and SqlClient does not put it back. The other sessions of the pool stay. Microsoft does not document a direct call, so `ClearPool` stays for the case that the connection is still open after it.

- [x] Do parallel calls of `RunTestAsync` need the fix too? They have it: the fix does not depend on who runs the tests.

## Docs to update
None: the docs do not say how DbLive ends the session, and what they say of the next test is right.

## Done when
- [x] With several threads, a correct test with a `setup.test.sql` passes in its first run next to a test with `with no revert` and one with `use` after `execute as`; an integration test in `SqlTestsInParallelTests` that finds no `FAILED` in the log
- [x] The same for parallel calls of `RunTestAsync`
- [x] The question above is answered

## Notes
- **Reproduced** on SQL Server 2017, 2022 and 2025, 2026-12-28: one test with `with no revert` next to six correct ones with a `setup.test.sql`. All six failed, with `RunAllTestsAsync` on 8 threads (then passed alone) and with parallel `RunTestAsync` calls.
- **`sp_reset_connection`**, verified with SqlClient 6.1.8:

  | Session | Called as | Answer | Connection |
  |---|---|---|---|
  | under another user, `with no revert` | stored procedure (2017, 2022, 2025) | Msg 596, `... the session is in the kill state.` | closed |
  | under its own user | stored procedure (2025) | no error | open |
  | either | text, `exec sp_reset_connection` (2025) | Msg 208, `Invalid object name` | open |

- After the reset the connection is closed, and Dapper opens a closed connection by itself. So the `rollback` after it must not run: with it `setup.test.sql` and a migration failed with `The transaction has aborted.` instead of the message about the user (verified).
- **Azure SQL Database**, verified 2026-12-29 through DbLive, with `with no revert` (`use` and `execute as login` do not run there):
  - The reset works: it answers `A severe error occurred on the current command.` (number 0) instead of Msg 596 and closes the connection, so the fallback to `ClearPool` does not run. A test, `setup.test.sql`, a migration with and without a transaction and a code file give the right message, and the next scripts run.
  - The bug itself was never there: with `ClearPool` the test next to it got another session too, but it joined the transaction as a distributed one, which Azure SQL supports, and the test passed. It only took longer: 1.7 seconds for the second connection instead of 0.36, once each, with SqlClient alone.
- Ways not taken:
  - **Run a test with `execute as` alone**, found by its text: does not help parallel `RunTestAsync` calls, and a test with a correct `revert` runs alone too.
  - **A connection pool of its own** for such a test: works with SqlClient alone (verified), but needs the search in the text and a second connection string.
  - **Fail the test**: it fails already when it ends without an error (1011), but its session goes back to the pool all the same.
  - **One open connection for a transaction**, as on PostgreSQL (`PostgreSqlConnections`): the script would not get a reset session any more. A `SET` of one code file would reach the next ones in the deployment transaction, and one of `setup.test.sql` the test. The session under the other user must still be ended.

## Result
- `MsSqlDA.EndSessionAsync` (new) ends the session when `REVERT` cannot go back; `RevertUserAsync` calls it instead of `ClearPool`. `EndTransactionGuardAsync` does not roll back on a closed connection.
- Tests: `SqlTestsInParallelTests`, two new tests with two cases each, for `RunAllTestsAsync` and for parallel `RunTestAsync` calls; all four fail without the fix. `CodeRetryInDeploymentTransactionTests` has a case for a code file with `with no revert` that fails in the deployment transaction; it passed before too.
- All of `DbLive.MSSQL.Tests` on SQL Server 2025; the tests of the user, the transaction, the parallel runs and the retry on 2017 too. On Azure SQL a program of its own, not kept.
