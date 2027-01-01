---
type: bug
priority: medium
created: 2026-12-26
closed: 2026-12-26
breaking: true
---
# SQL Server: a script that ends with `set noexec on` fails with "Sequence contains no elements"

## Release note
SQL Server: a script can skip its rest with `set noexec on`, also without `set noexec off` at the end, and **a script that leaves `SHOWPLAN` on fails**.

- **`NOEXEC`, `PARSEONLY`, `FMTONLY`.** DbLive turns them off after the script. DbLive 2.0.0 did not: a file of the Code folder with such an ending was recorded as applied, and its objects were not created. The next deployments skip the file, also with this version. If you have such a file, change it (a comment is enough), and DbLive runs it again. A script without a transaction of DbLive that ran `BEGIN TRANSACTION` before `NOEXEC` and did not commit it lost its changes without an error; now it fails with `The script left a transaction open: ...`.
- **`SHOWPLAN_XML`, `SHOWPLAN_ALL`, `SHOWPLAN_TEXT`.** SQL Server returns the plans of the statements after it and does not run them. The deployment fails now: `The script left SHOWPLAN on: ...`. Remove the statement from the script. In a migration that is applied already, remove the statements after it too, because they never ran, and deploy once with `RepairMigrationChecksums = true`.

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

Decided by the maintainer on 2026-12-26:

- [x] A script that leaves `NOEXEC` on works, with `PARSEONLY` and `FMTONLY`, which give the same answer. It is a deliberate way to skip the rest of a script, DbLive turns it off before the next one, and an error would stop a migration that is applied already and cannot be edited (`MigrationChecksumMismatchException`).
- [x] A script that leaves `SHOWPLAN_*` on fails, with an error that says to remove it: it has no use in a deployment.
- [x] The options are turned off only when the check does not give its row, each `SHOWPLAN` one as a command of its own, and then the check runs again. A usual script costs nothing more.
- [x] The same in `TryRollbackAsync` and in `ExecuteWithoutTransactionAsync`

Not taken: `set noexec off; ...` in the same command as the check, the first proposal. It needs no other round trip, but does not help with `SHOWPLAN_*`, so there would be two ways.

## Docs to update
- `docs/llms-full.txt` §6 (what is not retried), §10 (a script that leaves `NOEXEC` or `SHOWPLAN` on), §17
- `docs/deployment/migrations.md` ("NOEXEC and SHOWPLAN"), `docs/deployment/code.md` (what is not retried)

## Done when
- [x] A migration, a code file and a SQL test that end with `set noexec on` work, with tests on SQL Server
- [x] No transaction stays open on the pooled connection after such a script, also without a transaction of DbLive, with a test
- [x] A script that ends with `set showplan_xml on` gives an error that says why, with a test

## Notes
- 2026-12-26, verified on SQL Server 2025 with 2.0.0, a code file that ends with `set noexec on` or `set showplan_xml on`: the deployment succeeds, `commit transaction;` is not run, and the file is recorded as applied without its object. The next deployment skips it.
- 2026-12-26, verified with 2.0.0: an AfterDeploy script with `begin tran; create table ...` and then `set noexec on` succeeds, and the table is gone. This branch did the same before the fix.
- 2026-12-26, this branch before the fix, two code files, the first one with `set noexec on`: its open transaction kept the locks, and the deployment failed with `Execution Timeout Expired` after 30 seconds.
- 2026-12-26, verified on SQL Server 2025, `SqlClient` 6.1.8: `SHOWPLAN_*` off and then `NOEXEC`, `PARSEONLY` and `FMTONLY` off works once for each option and for two of them together. A `rollback` in the check does not run before that and runs after it. A login without the `SHOWPLAN` permission can run `set showplan_xml off`.
- 2026-12-26, verified, a database deployed by 2.0.0 and then by this branch: a code file that 2.0.0 recorded without its object is skipped while it is unchanged, and a comment added to it deploys it. An applied migration without its `SHOWPLAN` and what followed it fails with `MigrationChecksumMismatchException`, and deploys with `RepairMigrationChecksums = true`.
- 2026-12-26, DbUp (`dbup-core` 6.1.1, `dbup-sqlserver` 7.2.0) does not handle it, verified with all three transaction modes: one connection runs the whole upgrade, so `NOEXEC` and `SHOWPLAN` also skip the scripts after it and the rows of the journal. The upgrade reports success, and the next one fails with `There is already an object named 'T1'`.
- The check must stay without parameters: with them SqlClient runs it through `sp_executesql`, where a `SET` ends with the call (0099-07-02).
- `set noexec on` is a known way to skip the rest of a script with several `GO` batches: `if <condition> set noexec on`.

## Result
- `MsSqlDA.ReadStateAfterScriptAsync`: the first statements of DbLive after every script, on every path: `EndTransactionGuardAsync`, `ExecuteWithoutTransactionAsync` and `TryRollbackAsync`. When SQL Server gives no row, or a plan instead of it, it turns the options off and runs the check again.
- `DbLiveShowPlanLeftOnException`, internal, a `DbLiveSqlException` like the one of a transaction left open. `CodeItemDeployer` does not retry such a file. When the script also ended the transaction, that error comes first: what it committed stays.
- `breaking: true` because of `SHOWPLAN_*`: such a migration was deployed by 2.0.0.
- Tests: `ScriptLeavesExecutionOffTests` in `DbLive.MSSQL.Tests`, `CodeItemDeployerTests`.
- Runs: the solution (`Category!=LocalOnly`), 1444 tests in 7 projects, and `mkdocs build --strict` pass.
