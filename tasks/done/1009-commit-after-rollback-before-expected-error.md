---
type: bug
priority: medium
created: 2026-12-28
closed: 2026-12-28
breaking: true
---
# A test with `expect` passes although it committed rows after a rollback

## Release note
**SQL Server: a SQL test runs the code as the application does, without `IMPLICIT_TRANSACTIONS`.** DbLive 2.0.0 turned this setting on for tests, and some errors that the application gets did not come in a test.

To upgrade, run the tests:
- A test that now fails with `Transaction count after EXECUTE indicates a mismatching number of BEGIN and COMMIT statements` (Msg 266): one procedure begins a transaction and another one commits it. Your application gets this error too. Begin and commit in the same procedure.
- A procedure that returns with its transaction open fails the test with `The test left a transaction open: ...`, as before. The message now ends with Msg 266 of the server.
- What a test or the code it calls writes after the transaction of the test ended now stays in the test database, where other tests see it. An example is an error handler that rolls back and then writes a row to a log table. Before, DbLive rolled the row back. In a test that reads such a table, filter the rows of that test.

PostgreSQL: a test that ran `ROLLBACK` or `COMMIT` and then failed with an error now says that its transaction ended, and the error follows the message. A test that expects the error (`expect`) fails the same way. DbLive finds it with a savepoint, so `pg_export_snapshot()` no longer works in a test.

## Problem
Found by the code review of 2026-12-28.

0099-03-01 fails a test that committed its transaction before the error it expects. It looks only at the transaction that DbLive began. When the code under test rolls that one back and then commits another, the test passes and the committed rows stay in the test database. Verified through `RunTestAsync` on SQL Server 2025:

```sql
create or alter proc dbo.P as
begin try
	throw 50001, 'boom', 1;
end try
begin catch
	if @@trancount > 0 rollback;
	insert into dbo.T (Id) values (99);
	if @@trancount > 0 commit;
	throw;
end catch
```

```sql
select 'error' as expect, 'boom' as message;
exec dbo.P;                                    -- the test passes, the row 99 stays
```

The next test in the same database, `select Id from dbo.T; select 'empty' as assert;`, fails with `Expected 0 row(s), but 1 received.` Nothing points to the test that committed the row.

- **SQL Server**: DbLive runs the script with `IMPLICIT_TRANSACTIONS ON`, so the `insert` after the rollback opens a transaction, and the `commit` really commits it. The code under test can do it, not only the test file.
- **PostgreSQL**: only the test or `setup.test.sql` can do it, with `rollback; begin; insert ...; commit;`. A procedure cannot end the transaction of its caller. 0099-03-01 knew this case and left it out (its Notes).

Without an error the same script fails as it should: the IDs of the transactions differ (verified on SQL Server).

**On SQL Server the code after the rollback also runs in another way than in the application.** `IMPLICIT_TRANSACTIONS ON` changes almost nothing while the transaction of DbLive is open. When the code under test rolls it back, the setting stays on, and every statement after it opens a transaction that the application does not have. A test with `expect` is the only one that can pass after that, and it can hide a bug or fail for correct code. Verified with SqlClient alone on SQL Server 2017 and 2025; each procedure runs `rollback`, then the statements, then `throw 50001`:

| After the rollback | The application gets | The test gets |
|---|---|---|
| `insert; commit` (a bug) | 3902, then 50001 | 50001: it passes |
| `insert; rollback` (a bug) | 3903, then 50001 | 50001: it passes |
| `insert; save transaction s` (a bug) | 628 | 50001: it passes |
| `insert; if @@trancount > 0 throw 50009, ...` | 50001 | 50009: it fails (2025 only) |
| `insert; alter database current set recovery simple` | 50001 | 226, then 50001: it fails (2025 only) |

## Where
- `src/DbLive.MSSQL/MsSqlDA.cs:587`, `ExecuteGuardedAsync`: after an error it looks only for `#dblive_transaction`. The rollback removed that table, so a later `COMMIT` is not noticed.
- `src/DbLive.PostgreSQL/PostgreSqlDA.cs:462`, `TryFindCommitAsync`: `pg_xact_status` is asked only about the first transaction, which is `aborted`.
- `src/DbLive.MSSQL/MsSqlDA.cs:547`, `StartTransactionGuardSql`: turns `IMPLICIT_TRANSACTIONS` on for every script in a transaction, also for the script of a test (`ExecuteQueryMultipleAsync`).
- `src/DbLive.MSSQL/MsSqlDA.cs:787`, `GetTestError`: the first error of the server is the one that `expect` is compared with.
- `src/DbLive/Deployers/Testing/UnitTestItemRunner.cs:82`: one more check of the transaction after the test, on a connection of its own.
- `src/DbLive/Deployers/Testing/UnitTestItemRunner.cs:10`, `TransactionEndedMessage` and `TransactionCommittedMessage`: "DbLive rolled back what ran after it" becomes wrong for the script of a test on SQL Server.

## Fix
Decisions of the maintainer, 2026-12-28:

- **SQL Server: the script of a test runs with `IMPLICIT_TRANSACTIONS OFF`.** The setting is on only where the loss of the outer transaction always fails the script: migrations, breaking scripts, code files, BeforeDeploy and AfterDeploy in the deployment transaction, and `setup.test.sql`. There it keeps the statements after the end from being committed. The script of a test runs without it, with `expect` or not: DbLive does not know before the run which one it is. The code after a rollback then runs in autocommit mode, as in the application.
- **What the code writes after its rollback stays in the test database**, also a row of a log, which is a usual and correct handler (`uspLogError` in the AdventureWorks demo). Another test that reads the table sees it. This is the smaller harm: a hidden bug is worse than a row in a temporary database (1010). The docs say so.
- **No search for a commit in a second transaction on SQL Server.** DbLive uses only what it has already, the ID of the transaction and the table `#dblive_transaction`.
- **When a test fails for its transaction on SQL Server, the rule stays as it is:**

  | The test ended | It fails when |
  |---|---|
  | without an error | the ID of the transaction is another one |
  | with an error, also the expected one | the ID is another one and `#dblive_transaction` is still there: the code ran `COMMIT` |

  A rollback before an expected error passes. The usual handler (`if @@trancount > 0 rollback; throw`), `XACT_ABORT ON` and a failed conversion change the ID and remove the table too, and `expect` is made for the errors of such code.
- **SQL Server: Msg 266 that only the test gets does not count as the error of the code.** With the setting off SQL Server raises it when a procedure returns with a lower `@@trancount` than it was called with. A procedure that rolls back and does not rethrow does that in a test, where the count goes from 1 to 0, and not in the application, where it is 0 before and after (`inner swallows` in the table of Notes).
  - The count went down and another error follows: `expect` is compared with the next error.
  - The count went down and Msg 266 is the only error: the test fails with `TransactionEndedMessage`.
  - A `try` around the call catches Msg 266, and the code goes another way than in the application. DbLive cannot change that; the docs say it.
- **SQL Server: a test whose code leaves a transaction open keeps the message of DbLive**, `TransactionLeftOpenMessage`, with Msg 266 after it. The count went up there, and the application gets Msg 266 too.
- **Simplify the check on SQL Server.** After a test read everything in one query, then roll back, for a test with an error and without one:

  ```sql
  select current_transaction_id() as Id
       , @@trancount as TranCount
       , iif(object_id('tempdb..#dblive_transaction') is null, 0, 1) as Marker;
  if @@trancount > 0 rollback;
  set implicit_transactions off;
  ```

  The separate query for the table after an error goes away, and so does the call of `IsTransactionUsableAsync` after each test in `UnitTestItemRunner`. `setup.test.sql` that ran without an error is not rolled back: its test runs in the same transaction. `set implicit_transactions off` is for `setup.test.sql`, and for a test that turned the setting on itself. Migrations and code files do not change.
- **PostgreSQL: a test that ended its transaction before the error fails**, also with `ROLLBACK` and when nothing stays. An error there only aborts the transaction, and a procedure cannot end the one of its caller, so only the test or its `setup.test.sql` can have done it. A `savepoint` before the script, `rollback to savepoint` after the error: when that fails (`25P01`, `3B001`), the script ended the transaction. It replaces `pg_xact_status`.
- **SQL tests run only in a temporary database**, so rows that stay do no lasting harm. The docs say so, `CreateTester()` does not change: a task of its own, `1010-sql-tests-only-in-a-temporary-database.md`.

Questions:
- [x] SQL Server: may a test fail when its code began a second transaction and rolled it back too? No: with `XACT_ABORT ON` the usual handler that writes a log row does that (Notes).
- [x] PostgreSQL: may a test with `expect` fail for any `ROLLBACK` of its own before the error, also when nothing stays? Yes, as it does without an error.
- [x] If there is no good way to find it on one of the servers, is it enough to document there that such rows stay? Yes, on SQL Server.
- [x] Do it before 3.0.0? 0099-03-01 is not released yet. After the release the PostgreSQL part needs `breaking: true`: a test that passed would fail. Yes, together with 1010.
- [x] SQL Server: what to do with Msg 266 that only the test gets? Skip it when another error follows, otherwise fail with `TransactionEndedMessage` (Fix).
- [x] SQL Server: which message for a procedure that leaves a transaction open, now that the test gets Msg 266 for it? The one of DbLive, with Msg 266 after it (Fix).

## Docs to update
- `docs/llms/running-tests.txt` §8.2 ("A test must not end its transaction", "A `COMMIT` before an error"): PostgreSQL finds a `ROLLBACK` before the error too, with a savepoint instead of `pg_xact_status`; on SQL Server what the code writes after its rollback stays. "A test must not leave a transaction open": it says that a test gets no Msg 266. A `try` around a procedure that rolls back and does not rethrow catches a Msg 266 that the application does not get
- `docs/llms/writing-tests.txt` §8.3 (limits of `expect`: "It does not matter what the code does with the transaction after the error")
- `docs/llms/test-failures.txt` §17.2 (`The transaction of the test ended before the test did: ...`)
- `docs/llms/deployment.txt` §10 ("DbLive turns `IMPLICIT_TRANSACTIONS` on for every script in a transaction"): not for the script of a test
- `docs/llms/database.txt` (the provider differences: a script that ends the transaction of DbLive, a SQL test that leaves one open)
- `docs/unit-testing/index.md` ("Expected errors", "Code that rolls back the transaction", "Code that leaves a transaction open")

## Done when
- [x] SQL Server: the script of a test runs with `IMPLICIT_TRANSACTIONS OFF`; migrations, code files and `setup.test.sql` in a transaction still run with `ON`
- [x] SQL Server: a test that expects 50001 fails for `rollback; insert; commit; throw` (3902 comes first), and passes for the correct handlers of the table in Problem
- [x] SQL Server: the state of the transaction after a test comes from one query, and the tests of `SqlTestExpectedErrorTests`, `SqlTestTransactionTests`, `ScriptLeavesTransactionOpenTests` and `ScriptLeavesExecutionOffTests` pass, changed only where they assert that nothing stays after a rollback, or that a test gets no Msg 266
- [x] SQL Server, Msg 266 when the count went down: a test that expects 50001 passes when Msg 266 comes before it, and a test whose only error is Msg 266 fails with `TransactionEndedMessage`
- [x] SQL Server, Msg 266 when the count went up: the test fails with `TransactionLeftOpenMessage` and Msg 266 after it. Msg 266 is not skipped when another error follows, because the application gets it too
- [x] `UnitTestItemRunner` does not call `IsTransactionUsableAsync`, and a test whose transaction timed out or whose connection broke still fails
- [x] PostgreSQL: a test with `expect` that ended its transaction before the error fails, with each script of the table in Notes that does it, and those that keep it still pass
- [x] The same for `setup.test.sql` on PostgreSQL
- [x] The docs and the messages of `UnitTestItemRunner` say that on SQL Server what the code writes after its rollback stays
- [x] Integration tests on both providers, docs updated
- [x] `breaking: true` or not: `ON` for tests is released (2.0.0), so look for a test that passed there and fails now. One procedure begins a transaction and another one commits it: passes on 2.0.0, fails now with Msg 266 (Notes). So `breaking: true`
- [x] The release note of 0099-03-01 is still right, or corrected: still right, not changed

## Notes
- 2026-12-28, verified through `RunTestAsync` on SQL Server 2025 (SqlClient 6.1.8). Every script is a `catch` block that starts with `if @@trancount > 0 rollback` and ends with `throw`; the test expects the error and passes in all cases. The last two columns are of the same procedures on a plain `SqlConnection` in a `TransactionScope`, with `IMPLICIT_TRANSACTIONS ON`:

  | After the rollback | Row stays | Transactions begun (SqlClient) | `@@trancount` after the error |
  |---|---|---|---|
  | nothing | no | 0 | 0 |
  | `insert` | no | 1 | 1 |
  | `insert; if @@trancount > 0 commit` | **yes** | 1 | 0 |
  | `insert; commit` | **yes** | 1 | 0 |
  | `begin tran; insert; commit` | no | 1 | 1 |
  | `begin tran; insert; while @@trancount > 0 commit` | **yes** | 1 | 0 |
  | `insert; rollback` | no | 1 | 0 |
  | `insert; commit; insert` | **yes**, the first | 2 | 1 |

- `begin tran; insert; commit` leaves nothing, because with `IMPLICIT_TRANSACTIONS ON` the `begin tran` opens two levels and the `commit` closes one. 0099-03-01 tested only this form (`RollbackThenCommit`) and concluded that nothing stays on SQL Server after a rollback and a commit. That holds only for this form.
- `rollback; insert; commit; throw` in the test file itself leaves the row too (verified, SQL Server 2025).
- 2026-12-28, verified through `RunTestAsync` on PostgreSQL 19 (Npgsql 10.0.1). The test expects the error and passes in all cases. The last column is of the same scripts on a plain `NpgsqlConnection`:

  | Before the error | Row stays | `25P01` on the `rollback` after the error |
  |---|---|---|
  | `insert` | no | no |
  | `savepoint s; insert; rollback to savepoint s` | no | no |
  | `rollback; insert` | no | yes |
  | `rollback; insert; commit` | **yes** | yes |
  | `rollback; begin; insert; commit` | **yes** | yes |
  | `rollback and chain; insert; commit` | **yes** | yes |
  | `rollback; begin; insert; commit; begin` | **yes** | no |

- 2026-12-28, looked for a way to find the second commit on SQL Server; not taken (decision above). Verified on plain connections, on SQL Server 2017 and 2025 unless said otherwise:

  | Signal | Why it does not do |
  |---|---|
  | statistics of SqlClient, more transactions begun than open | also after `rollback`, a log row and `throw` with `XACT_ABORT ON`, and after a handler in a handler: nothing stays there |
  | a cursor with `CURSOR_CLOSE_ON_COMMIT` | a commit and a rollback do the same to it, `ON` and `OFF` |
  | the counter `Write Transactions/sec` | grows after a rollback too |
  | `WRITELOG` waits of the session | also after the rollback of 100000 rows (3 runs of 15), and never with delayed durability (2025) |
  | `sys.fn_dblog` (2025) | not documented, and `db_owner` may not read it |
  | the number of rows in `sys.partitions` before and after | right in all 17 scripts, but blind to an `update`, and it sees rows of other sessions that are not committed |
  | the trace events of SqlClient 6.1.8 (`Microsoft.Data.SqlClient.EventSource`, 2025) | they show that a transaction began, not how it ended |

- 2026-12-28, maintainer: `IMPLICIT_TRANSACTIONS` may be on only while there is an outer transaction, where it changes nothing for a migration or a code file. Without one it opens a transaction that the code does not have. DbLive keeps this rule when a script starts, but the code under test can end the outer transaction in the middle of the script, and DbLive cannot turn the setting off at that moment. Hence `OFF` for the script of a test (Fix). It replaces the decision of the same day to change nothing there but the docs.
- 2026-12-28, verified with SqlClient 6.1.8 alone, not through DbLive, the same on SQL Server 2017 and 2025: the errors in their order, and the rows that stay. The application calls the procedure without a transaction; a test calls it in a `TransactionScope`, with `#dblive_transaction`:

  | Procedure | Application | Test, `ON` | Test, `OFF` |
  |---|---|---|---|
  | `rollback; throw` | 50001, 0 rows | 50001, 0 rows | 50001, 0 rows |
  | `rollback; raiserror` | 50000, 0 rows | 50000, 0 rows | 50000 + 266, 0 rows |
  | `rollback; insert; throw`, also with `XACT_ABORT ON` | 50001, 1 row | 50001, 0 rows | 50001, 1 row |
  | `rollback; begin tran; insert; commit; throw` | 50001, 1 row | 50001, 0 rows | 50001, 1 row |
  | `rollback; insert; if @@trancount > 0 commit; throw` | 50001, 1 row | 50001, 1 row | 50001, 1 row |
  | `rollback; insert; commit; throw` | 3902 + 50001, 1 row | 50001, 1 row | 3902 + 50001, 1 row |
  | `rollback; insert; rollback; throw` | 3903 + 50001, 1 row | 50001, 0 rows | 3903 + 50001, 1 row |
  | `rollback; insert; save tran s; throw` | 628, 1 row | 50001, 0 rows | 628, 1 row |
  | commits the transaction of its caller, `throw` | 50001, 1 row | 50001, 1 row | 50001, 1 row |
  | inner swallows (rolls back, no rethrow); `throw` | 50001, 0 rows | 50001, 0 rows | **266** + 50001, 0 rows |
  | the same in a `try` that rethrows | 50001, 0 rows | 50001, 0 rows | **266**, 0 rows |
  | inner leaves a transaction open; `throw` | 266 + 50001, 0 rows | 50001, 0 rows | 266 + 50001, 0 rows |

  The two cases of `inner swallows` are the only ones where `OFF` gives another first error than the application. The query of the Fix told a commit from a rollback in all of them with `OFF` too: the table was there only after the commit of the transaction of the caller, and while the transaction was still open (the same ID).

- 2026-12-28, the query of the Fix: a prototype with 20 scripts on SQL Server 2017 and 2025 gave the right state of the transaction in all of them, also with `NOEXEC` left on. An earlier form of it (first the rollback, then the table) took 4.4 ms per small test on SQL Server 2025, against 5.7 ms for the queries of today.
- 2026-12-28, the savepoint: verified on PostgreSQL 19 (Npgsql 10.0.1) with 14 scripts, those of the table above and `rollback`, `rollback; begin; insert`, `commit`, `commit; begin`, `commit and chain`, an error in a procedure and a `commit` in it (`2D000`). `rollback to savepoint` failed after every script that ended the transaction, and only after those. It also finds `rollback; begin; insert; commit; begin`, which the warning `25P01` misses. Not tried: what it costs per test, and statements that behave differently under a savepoint (`pg_export_snapshot`).
- 2026-12-28, difference from the Fix, not decided by the maintainer: **only the Msg 266 whose count goes from 1 to 0 is skipped**, not every one whose count went down. From 2 to 1 or from 2 to 0 the code under test had a transaction of its own, and the application gets Msg 266 too. No property of `SqlError` has the counts, only the text: the count before comes first in all 22 languages of `sys.messages` (SQL Server 2025).
- 2026-12-28, difference from the Fix, not decided by the maintainer: **the rollback in the query after a test is conditional.** DbLive rolls back only a transaction that is not its own or that the test left open; one that the test kept is rolled back by the scope, as before. Verified on SQL Server 2017 and 2025: when a test ran `execute as user = ...` without `revert`, a rollback in the query leaves its session in the pool, and the next test fails with `Cannot continue the execution because the session is in the kill state.` With the conditional rollback it does not (2025). The same error comes when the code under test itself rolls back, on 2.0.0 too: 1011.
- 2026-12-28, SqlClient 6.1.8, verified on SQL Server 2017 and 2025: an error after a result set comes in an exception of its own, and the reader goes on after it. With an error before the first result set there is one exception with all errors, no reader, and the result sets are lost. So Msg 266 in the Arrange part, before `expect`, still fails the test when another error follows. The docs say so.
- 2026-12-28, run on DbLive.MSSQL 2.0.0 and on this change, SQL Server 2025: `exec dbo.BeginOnly; exec dbo.CommitOnly;` and `begin transaction; exec dbo.CommitOnly;`, each with an assert after it, pass on 2.0.0 and fail now with Msg 266.
- 2026-12-28, the savepoint: right for 17 scripts on PostgreSQL 13 and 19. No measurable cost: the median of a small test is 2.297 ms with it and 2.282 ms without on 19, 2.380 and 2.389 ms on 13. Two statements behave differently under it: `pg_export_snapshot()` fails with `25001` (`cannot export a snapshot from a subtransaction`), and `xmin = pg_current_xact_id()::xid` is false for the rows of the test.
- 2026-12-28, the rollback to the savepoint goes through `NpgsqlCommand`, not Dapper. Dapper opens a broken connection again, the new session has no transaction (`25P01`), and a test whose session had ended read as one that ended its transaction.

## Result
SQL Server (`MsSqlDA`):
- A test runs through `ExecuteTestGuardedAsync`, without `IMPLICIT_TRANSACTIONS`. Migrations, code files and `setup.test.sql` keep the setting (`ExecuteGuardedAsync`).
- After a test, and after an error of `setup.test.sql`, one query reads the ID of the transaction, `@@trancount` and the table `#dblive_transaction`, and rolls back what DbLive did not begin.
- Msg 266 from 1 to 0 is skipped (`IsTransactionCountErrorOfTest`). A transaction left open gives `TransactionLeftOpenMessage` with Msg 266 after it.

PostgreSQL (`PostgreSqlDA`): the savepoint `dblive_test` before the test and before `setup.test.sql` replaces `pg_xact_status`.

`UnitTestItemRunner` has no check of its own after the test, and its messages say what stays in the database.

Two differences from the Fix, both in Notes: which Msg 266 is skipped, and the conditional rollback.

Tests: `SqlTestExpectedErrorTests` on both providers, `SqlTestTransactionTests`, `ScriptLeavesTransactionOpenTests`, `TransactionTimeoutTests` on both providers, `MsSqlDATransactionCountErrorTests` (new), `UnitTestItemRunnerTests`. All test projects pass, `DbLive.PostgreSQL.Tests` also with Npgsql 11; the tests of the category `LocalOnly` in the demo projects were not run.

Found on the way: 1011.
