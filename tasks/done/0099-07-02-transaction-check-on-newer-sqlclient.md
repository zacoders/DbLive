---
type: bug
priority: high
created: 2026-12-23
closed: 2026-12-23
---
# SQL Server: with Microsoft.Data.SqlClient 6.1.5 or later, a script that ends its transaction fails with Msg 266 instead of the DbLive error

## Release note
SQL Server: a script that ends the transaction of DbLive or leaves one open fails with the error that says so (`The script ended the transaction ...`, `The script left a transaction open ...`) also when the project uses `Microsoft.Data.SqlClient` 6.1.5 or later. DbLive 2.0.0 failed with `Transaction count after EXECUTE indicates a mismatching number of BEGIN and COMMIT statements` then.

## Problem
DbLive checks after a script that its transaction is still the same one (0096-87, 0096-178). When the script ended the transaction or left one open, the check rolls back and returns the result, and DbLive throws `DbLiveTransactionEndedException` or `DbLiveTransactionLeftOpenException`.

With `Microsoft.Data.SqlClient` 6.1.5 or later the check itself fails instead, and the user sees a `DbLiveSqlException` that says nothing about the script:

`Transaction count after EXECUTE indicates a mismatching number of BEGIN and COMMIT statements. Previous count = 1, current count = 0.`

DbLive 2.0.0 references 6.1.4 and has the same check, so it affects every project that brings a later `SqlClient`. The deployment still fails; the error and the handling that depends on its type are wrong.

Cause: the check has parameters, so SqlClient runs it through `sp_executesql`. The `rollback` inside it changes `@@trancount`, and SQL Server raises Msg 266 when `sp_executesql` returns, after the result. `ExecuteScalar` of 6.1.4 loses an error that comes after the result; 6.1.5 fixed that (dotnet/SqlClient#3736).

Found while working on 0099-07-01. Verified: 23 tests of `DbLive.MSSQL.Tests` fail with 6.1.8, the same number with 6.1.5, none with 6.1.4.

## Where
`src/DbLive.MSSQL/MsSqlDA.cs`: `EndTransactionGuardSql`, `EndTransactionGuardAsync`.

## Fix
Decision of the maintainer, 2026-12-23: after the script read the ID and the count of the transaction with a constant batch without parameters, as before it, compare the two states in C#, and roll back with a command of its own. SQL Server raises no Msg 266 for a batch.

The other way was the same check as one batch with the two numbers in its text. It works too, but the SQL is built for each script.

## Done when
- [x] The tests of the check pass with `SqlClient` 6.1.8
- [x] They pass with 7.1.2 too, the latest 7.x

## Notes
- Verified on SQL Server 2025 with 6.1.4, 6.1.5, 6.1.8 and 7.1.2: the old check fails only when it has something to roll back, that is, a transaction that the script left open, or one that its statements after the `COMMIT` or `ROLLBACK` opened. A script that ends with its `COMMIT` or `ROLLBACK` got the right error with every version.
- Verified: `set implicit_transactions off` of the old check had no effect, `sp_executesql` restores the setting when it returns. It did no harm: the setting is reset when the pooled connection is reused, also inside a `TransactionScope`. In a batch without parameters it works.
- Dead end (verified): the literal tokens of Dapper (`{=id}`, `{=tranCount}`) do not help, 23 tests still fail. Probably Dapper takes `@@trancount` for the parameter `tranCount` and still sends it.
- The other places that roll back (`RollbackOpenTransactionSql`, `TryRollbackAsync`) have no parameters, so they are not affected.
- No new test: `ScriptEndsTransactionTests`, `ScriptLeavesTransactionOpenTests`, `SqlTestTransactionTests` and `CodeRetryInDeploymentTransactionTests` fail without the fix now that `SqlClient` is 6.1.8.
- No change in the docs: they describe the errors that the fix brings back.

## Result
- `EndTransactionGuardSql` reads the state of the transaction like `StartTransactionGuardSql`, and `EndTransactionGuardAsync` compares the two and rolls back when the script ended the transaction or left one open. One more round trip, only for such a script.
- Tests: all 211 tests of `DbLive.MSSQL.Tests` pass with 6.1.8, and the 38 tests of the four classes above with 7.1.2.
