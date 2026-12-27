---
type: bug
priority: low
created: 2026-12-27
---
# SQL Server: the timeout of a SQL test starts again on every result set

## Problem
Found while working on 1002.

`UnitTestItemTimeout` is the timeout of the whole test file. On SQL Server a test can run longer: SqlClient starts the command timeout of a reader again on every result set. A test of two parts of 0.8 s, each with a result set, passes in 1.58 s with `UnitTestItemTimeout` `00:00:01` (verified, Microsoft.Data.SqlClient 6.1.8). The transaction of the test, twice the setting, is the only limit then.

SQL Server keeps a small result set until the end of the batch, so it takes `raiserror ... with nowait` between the parts, or result sets of some kilobytes. PostgreSQL does not have the problem: the timeout is a token there.

## Where
`src/DbLive.MSSQL/MsSqlDA.cs`: `QueryMultipleAsync`

## Fix
The token of `ScriptTimeout.CreateCancellation()` in every call of the reader, as `ExecuteUnlessTestAsync` does since 1002 and `QueryMultipleAsync` of `PostgreSqlDA` does.

## Done when
- [ ] Such a test fails with `ExecutionTimeoutException` at its timeout, with an integration test
- [ ] The errors of a test, also an expected one, are as before
