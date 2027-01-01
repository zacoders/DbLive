---
type: bug
priority: low
created: 2026-12-27
closed: 2026-12-27
breaking: true
---
# SQL Server: the timeout of a SQL test starts again on every result set and every row

## Release note
**SQL Server: `UnitTestItemTimeout` limits the whole SQL test, whatever it returns.** Before, the time started again with every result set and every row that the test returned. A test with several result sets or slow rows could run longer than the setting and pass, and an endless loop with a `select` in it did not stop. Now DbLive cancels the test when its time runs out, as on PostgreSQL, and it fails with `Execution Timeout Expired. The script ran longer than its timeout of 00:01:00.` The limit is exact: it is no longer rounded up to whole seconds.

To upgrade, run the tests. A test that fails with this error took longer than `UnitTestItemTimeout` before too: raise the setting in `settings.json`, or make the test faster. The default is 1 minute, so most projects have nothing to do.

## Problem
Found while working on 1002.

`UnitTestItemTimeout` is the timeout of the whole test file. On SQL Server a test can run longer: SqlClient starts the command timeout of a reader again in every call of it, so on every result set and on every row. A test of two parts of 0.8 s, each with a result set, passes in 1.58 s with `UnitTestItemTimeout` `00:00:01` (verified, Microsoft.Data.SqlClient 6.1.8).

The transaction of the test, twice the setting, does not limit it either: the end of the transaction does not stop the script. The test runs to its end and fails only then (verified, Notes).

SQL Server keeps a small result set until the end of the batch, so it takes `raiserror ... with nowait` between the parts, or result sets of some kilobytes. PostgreSQL does not have the problem: the timeout is a token there.

## Where
`src/DbLive.MSSQL/MsSqlDA.cs`: `QueryMultipleAsync`

## Fix
The token of `ScriptTimeout.CreateCancellation()` in every call of the reader, as `ExecuteUnlessTestAsync` does since 1002 and `QueryMultipleAsync` of `PostgreSqlDA` does. The command timeout stays as a second limit (maintainer, 2026-12-27).

## Docs to update
- `docs/llms-full.txt`: §10 (script timeouts), §17 (`ExecutionTimeoutException`)
- `docs/project/configuration.md` (section on timeouts)

## Done when
- [x] Such a test fails with `ExecutionTimeoutException` at its timeout, with an integration test
- [x] The errors of a test, also an expected one, are as before
- [x] Docs updated

## Notes
- 2026-12-27: tests with `UnitTestItemTimeout` `00:00:01`, so a transaction of 2 s, on SQL Server 2025 (verified):

    | Test | Before | With the token |
    |---|---|---|
    | 2 parts of 0.8 s, each with a result set | no timeout, 1.6 s | timeout, 1.02 s |
    | 6 parts of 0.8 s | to its end, 4.7 s, then the timeout of the transaction | timeout, 1.02 s |
    | 12 parts of 0.8 s | to its end, 9.4 s, then the timeout of the transaction | not run |
    | one result set, 8 rows of about 0.5 s | to its end, 4.3 s, then the timeout of the transaction | timeout, 1.03 s |
    | `waitfor` without a result set | timeout, 1.02 s | timeout, 1.01 s |

- 2026-12-27: a loop of `select` without a pause, 20 s long, with a timeout of 0.5 s stops after 0.54 s with the token; without it the same loop, 8 s long, ran to its end (verified). So the token also gives a timeout under one second, which the command timeout rounds up to one second.
- 2026-12-27: SqlClient gives the cancel as a `TaskCanceledException` or as a `SqlException`, depending on where the cancel finds it (verified). Either is the inner exception of `ExecutionTimeoutException`.
- 2026-12-27: `CommandTimeout = 0`, as on PostgreSQL, was not taken: the command timeout costs nothing and stays as a second limit, if the cancel does not end the command (maintainer, 2026-12-27).
- `setup.test.sql` does not have the problem: it runs with `ExecuteNonQueryAsync`, whose command timeout is of the whole batch (verified in 1002).

## Result
A SQL test on SQL Server stops at `UnitTestItemTimeout`, whatever it returns.

- **The change**: `MsSqlDA.QueryMultipleAsync` and `ReadResultAsync` pass the token of the script timeout to every call of the reader. A cancel becomes `ExecutionTimeoutException`, as in `ExecuteUnlessTestAsync`.
- `breaking: true`: a test that passed after its timeout fails now.
- No public API and no new value in the `dblive` tables: `MinCompatibleVersion` stays.
- **Docs**: §10 and §17 of `docs/llms-full.txt`, `docs/project/configuration.md`, the comments of `ExecutionTimeoutException` and `ScriptTimeout`.
- **Tests**: `CommandTimeoutTests.Timeout_of_a_sql_test_is_of_the_whole_file_whatever_it_returns` of `DbLive.MSSQL.Tests`, with several result sets and with slow rows. Without the token both fail (verified). The errors of a test: the tests of `SqlTestExpectedErrorTests` and `SqlTestTransactionTests` pass unchanged.

## See also
- `1002-test-deployed-as-code.md`: the same for a deployed script that is read with a reader
- `0096-107-postgresql-script-timeout-restarts-on-notice.md`: the timeout that starts again on PostgreSQL
