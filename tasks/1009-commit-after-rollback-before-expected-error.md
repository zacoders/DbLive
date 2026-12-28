---
type: bug
priority: medium
created: 2026-12-28
---
# A test with `expect` passes although it committed rows after a rollback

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

## Where
- `src/DbLive.MSSQL/MsSqlDA.cs:587`, `ExecuteGuardedAsync`: after an error it looks only for `#dblive_transaction`. The rollback removed that table, so a later `COMMIT` is not noticed.
- `src/DbLive.PostgreSQL/PostgreSqlDA.cs:462`, `TryFindCommitAsync`: `pg_xact_status` is asked only about the first transaction, which is `aborted`.
- `src/DbLive/Deployers/Testing/UnitTestItemRunner.cs:82`: one more check of the transaction after the test, on a connection of its own.

## Fix
Decisions of the maintainer, 2026-12-28:

- **No search for a commit in a second transaction on SQL Server.** The case is rare and the code under test makes it itself: it ends the transaction of the test and commits another one. DbLive uses only what it has already, the ID of the transaction and the table `#dblive_transaction`. The docs say that such rows stay.
- **The rule on SQL Server stays as it is:**

  | The test ended | It fails when |
  |---|---|
  | without an error | the ID of the transaction is another one |
  | with an error, also the expected one | the ID is another one and `#dblive_transaction` is still there: the code ran `COMMIT` |

  A rollback before an expected error passes. The usual handler (`if @@trancount > 0 rollback; throw`), `XACT_ABORT ON` and a failed conversion change the ID and remove the table too, and `expect` is made for the errors of such code.
- **Simplify the check on SQL Server.** After a test read everything in one query, then roll back, for a test with an error and without one:

  ```sql
  select current_transaction_id() as Id
       , @@trancount as TranCount
       , iif(object_id('tempdb..#dblive_transaction') is null, 0, 1) as Marker;
  if @@trancount > 0 rollback;
  set implicit_transactions off;
  ```

  The separate query for the table after an error goes away, and so does the call of `IsTransactionUsableAsync` after each test in `UnitTestItemRunner`. `setup.test.sql` that ran without an error is not rolled back: its test runs in the same transaction. Migrations and code files do not change.
- **PostgreSQL: a test that ended its transaction before the error fails**, also with `ROLLBACK` and when nothing stays. An error there only aborts the transaction, and a procedure cannot end the one of its caller, so only the test or its `setup.test.sql` can have done it. A `savepoint` before the script, `rollback to savepoint` after the error: when that fails (`25P01`, `3B001`), the script ended the transaction. It replaces `pg_xact_status`.
- **SQL tests run only in a temporary database**, so rows that stay do no lasting harm. The docs say so, `CreateTester()` does not change: a task of its own, `1010-sql-tests-only-in-a-temporary-database.md`.

Questions:
- [x] SQL Server: may a test fail when its code began a second transaction and rolled it back too? No: with `XACT_ABORT ON` the usual handler that writes a log row does that (Notes).
- [x] PostgreSQL: may a test with `expect` fail for any `ROLLBACK` of its own before the error, also when nothing stays? Yes, as it does without an error.
- [x] If there is no good way to find it on one of the servers, is it enough to document there that such rows stay? Yes, on SQL Server.
- [x] Do it before 3.0.0? 0099-03-01 is not released yet. After the release the PostgreSQL part needs `breaking: true`: a test that passed would fail. Yes, together with 1010.

## Docs to update
- `docs/llms/running-tests.txt` §8.2 ("A test must not end its transaction", "A `COMMIT` before an error"): PostgreSQL finds a `ROLLBACK` before the error too, with a savepoint instead of `pg_xact_status`; on SQL Server the rows of a transaction that the code commits after its rollback stay
- `docs/llms/writing-tests.txt` §8.3 (limits of `expect`: "It does not matter what the code does with the transaction after the error")
- `docs/llms/test-failures.txt` §17.2 (`The transaction of the test ended before the test did: ...`)
- `docs/unit-testing/index.md` ("Expected errors", "Code that rolls back the transaction")

## Done when
- [ ] SQL Server: the state of the transaction after a test comes from one query, and the tests of `SqlTestExpectedErrorTests`, `SqlTestTransactionTests`, `ScriptLeavesTransactionOpenTests` and `ScriptLeavesExecutionOffTests` still pass
- [ ] `UnitTestItemRunner` does not call `IsTransactionUsableAsync`, and a test whose transaction timed out or whose connection broke still fails
- [ ] PostgreSQL: a test with `expect` that ended its transaction before the error fails, with each script of the table in Notes that does it, and those that keep it still pass
- [ ] The same for `setup.test.sql` on PostgreSQL
- [ ] The docs say that on SQL Server the rows of a second transaction stay
- [ ] Integration tests on both providers, docs updated
- [ ] The release note of 0099-03-01 is still right, or corrected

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

- 2026-12-28, the query of the Fix: a prototype with 20 scripts on SQL Server 2017 and 2025 gave the right state of the transaction in all of them, also with `NOEXEC` left on. An earlier form of it (first the rollback, then the table) took 4.4 ms per small test on SQL Server 2025, against 5.7 ms for the queries of today.
- 2026-12-28, the savepoint: verified on PostgreSQL 19 (Npgsql 10.0.1) with 14 scripts, those of the table above and `rollback`, `rollback; begin; insert`, `commit`, `commit; begin`, `commit and chain`, an error in a procedure and a `commit` in it (`2D000`). `rollback to savepoint` failed after every script that ended the transaction, and only after those. It also finds `rollback; begin; insert; commit; begin`, which the warning `25P01` misses. Not tried: what it costs per test, and statements that behave differently under a savepoint (`pg_export_snapshot`).
