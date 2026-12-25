---
type: bug
priority: medium
created: 2026-12-26
---
# SQL Server: a script that ends with `set noexec on` fails with "Sequence contains no elements"

## Problem
Found by a code review of the branch before 3.0.0. A regression: DbLive 2.0.0 deploys such a migration.

After a script DbLive checks that its transaction is still open, with a `select` on the same connection. When the script left `NOEXEC` on, SQL Server compiles that `select` and does not run it, so no row comes. Since 0099-07-02 the check reads the row with `QuerySingleAsync`, which throws. Before, it read a scalar and took the missing value for "the transaction is still open".

Verified on SQL Server 2025 with this migration:

```sql
create table dbo.T1 ( id int );
go
set noexec on;
go
create table dbo.T2 ( id int );
```

- 2.0.0: the migration is deployed, and the next one runs too.
- This branch: `MigrationDeploymentException`, `Sequence contains no elements`, and `T1` is rolled back. The message says nothing about `noexec`.
- This branch, a code file with the same ending: fails too, and its rollback is not run either, for the same reason. The connection goes back to the pool with the transaction open and keeps its locks: a query on `sys.objects` in another session timed out.

A SQL test that ends this way fails with the same error.

**Without a transaction of DbLive** (`TransactionWrapLevel: None`, BeforeDeploy and AfterDeploy scripts) nothing fails, but the check for a transaction that the script left open finds nothing. Verified for its SQL: under `NOEXEC` it returns no row, read as 0, and `@@trancount` is still 1 after it. 2.0.0 has the same.

## Where
- `src/DbLive.MSSQL/MsSqlDA.cs:496`: `EndTransactionGuardAsync`, the check and its rollback
- `src/DbLive.MSSQL/MsSqlDA.cs:553`: `TryRollbackAsync`
- `src/DbLive.MSSQL/MsSqlDA.cs:347`: `ExecuteInOwnTransactionAsync`, its `commit transaction;` is not run under `NOEXEC` either
- `src/DbLive.MSSQL/MsSqlDA.cs:382`: `ExecuteWithoutTransactionAsync`, the check with `RollbackOpenTransactionSql`

## Fix
Turn the options off before DbLive runs a statement of its own after a script, also after an error of the script. What the server does with the check, verified on SQL Server 2025 with `SqlClient` 6.1.8:

| The script left on | The check gives | `set noexec off; set parseonly off; set fmtonly off;` before the check, in the same command |
| --- | --- | --- |
| `NOEXEC`, `PARSEONLY`, `FMTONLY` | no row | works |
| `SHOWPLAN_TEXT`, `SHOWPLAN_ALL`, `SHOWPLAN_XML` | the plan instead of the row | does not help: the plan of that command comes |

`set showplan_xml off;` (and `_text`, `_all`) works as a command of its own.

- [ ] `NOEXEC`, `PARSEONLY` and `FMTONLY` off, in the same command as the check, so without another round trip
- [ ] When the check still does not give its row (`SHOWPLAN_*`), an error that names the cause instead of `Sequence contains no elements`, and a rollback that works: the three `SHOWPLAN` options off, each as a command of its own
- [ ] The same in `TryRollbackAsync` and in `ExecuteWithoutTransactionAsync`

## Docs to update
- `docs/llms-full.txt` §17, only when `SHOWPLAN_*` gets an error of its own

## Done when
- [ ] A migration, a code file and a SQL test that end with `set noexec on` work, with tests on SQL Server
- [ ] No transaction stays open on the pooled connection after such a script, also without a transaction of DbLive, with a test
- [ ] A script that ends with `set showplan_xml on` gives an error that says why, with a test

## Notes
- 2.0.0 and a code file with this ending, read in the code, not run: the check takes the transaction for open, `commit transaction;` is not run, and the file is recorded as applied although its objects are rolled back. If a test confirms it, the release note has to say so. Without it the note is `None.` for the regression itself, which was never released.
- The check must stay without parameters: with them SqlClient runs it through `sp_executesql`, where a `SET` ends with the call (0099-07-02).
- `set noexec on` is a known way to skip the rest of a script with several `GO` batches: `if <condition> set noexec on`.
