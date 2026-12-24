---
type: bug
priority: medium
created: 2026-12-24
---
# A test with `expect` passes although it committed its transaction

## Problem
A test that runs `COMMIT` before the error it expects passes, and what it committed stays in the database. DbLive says nothing. Verified through `RunTestAsync` on SQL Server 2025 and PostgreSQL 18:

```sql
insert into dbo.Orders (Id) values (77);

select 'error' as expect, 'boom' as message;

commit;
insert into dbo.Orders (Id) values (78);   -- rolled back
throw 50001, 'boom', 1;                    -- the test passes, the row 77 stays
```

Without an error the same test fails: `The transaction of the test ended before the test did: ...`.

Why it matters:
- The rows stay in the test database of `[SqlFact]`, and the other tests see them. Then another test fails, and nothing points to the one that committed. A database tested with `RunAllTestsAsync` keeps them.
- SQL Server: the `COMMIT` can be in the code under test. A procedure that commits the transaction of its caller (`if @@trancount > 0 commit;`) and then raises an error has a bug, and the test of that error hides it.
- PostgreSQL: only a `COMMIT` in the test itself does it. In a procedure it fails with `2D000`.

A test without `expect` has a smaller form of the problem: it fails with the error of its script, and the message does not say that rows stayed.

## Where
- `src/DbLive.MSSQL/MsSqlDA.cs`, `src/DbLive.PostgreSQL/PostgreSqlDA.cs`: `ExecuteGuardedAsync`. When the script fails, its error is thrown, whatever happened to the transaction.
- `src/DbLive/Deployers/Testing/UnitTestItemRunner.cs`: the `catch` for `TestError` does not check the transaction.

The transaction is not checked because an error may end it too: a handler with `rollback`, `XACT_ABORT ON`, a failed conversion. A test that expects such an error must pass (0099-03). So "the transaction ended" is not enough. DbLive has to know whether it was committed or rolled back.

## Fix
Both servers can tell a commit from a rollback (Notes, verified with the drivers alone; nothing is written in DbLive yet).

- [ ] **PostgreSQL**: after the error of a test, ask `pg_xact_status(<id>)`: `committed`, `aborted` or `in progress`. DbLive already reads the ID of the transaction before the script. On another connection, outside the transaction of the test: its session may be in an aborted transaction block.
- [ ] **SQL Server** has no such function. A marker tells: `create table #dblive_transaction ( Id int )` in the transaction of the test, right before its script. After the error DbLive rolls back what is still open, which it does with every test anyway, and looks for the table: a rollback removed it, a commit kept it. The ID of the transaction is not needed for it.
  - One name for all tests: a table with one `#` belongs to its session, and each test has a connection of its own. The reset of the session drops a table that a commit kept, when the pool gives the connection to the next test.
  - It is in `tempdb`, needs no permission, and adds nothing to the database of the user.
- [ ] The test fails with the message that its transaction ended before the test did, and the error of the script after it.
- [ ] The comparison of the IDs after a script without an error stays as it is (`ExecuteGuardedAsync`).

Open questions:
- [ ] The marker costs about 0.7 ms per test on SQL Server. Create it for every test, or only when the text of the test has the word `expect`? The second is free for the other tests, but does not cover a test that fails with an error it does not expect.
- [ ] A test without `expect` that committed and then failed: add to its error that the transaction was committed and rows stayed?
- [ ] Do it before 3.0.0? `expect` is not released yet, so now the change breaks nobody. After the release a test that passed would fail (`breaking: true`), and 3.0.0 is to take everything of #99 that does so ("Release" in `0099-unit-testing-improvements.md`).

## Docs to update
- `docs/llms-full.txt` §0 rule 19, §8.2 (step 4), §8.3 ("Limits of `expect`": remove the limit), §17 (the message)
- `docs/unit-testing/index.md` ("Code that rolls back the transaction")

## Done when
- [ ] A test with `expect` that committed its transaction fails on SQL Server and PostgreSQL, also when a procedure committed it (SQL Server)
- [ ] A test with `expect` still passes after a handler with `rollback`, `XACT_ABORT ON`, a failed conversion, a balanced `begin transaction ... commit` and a rollback to a savepoint
- [ ] Integration tests on both providers, docs updated

## Notes
- 2026-12-24: found while closing 0099-03, which describes it in the docs as a limit. The maintainer asked for an item, to see whether it can be solved, and made it a task the same day.
- 2026-12-24, verified on SQL Server 2025 (SqlClient 6.1.8, a `Serializable` `TransactionScope`, `IMPLICIT_TRANSACTIONS ON`, as DbLive runs a test). The marker gave the right answer in all cases, with the ID and without it:

  | Script, then an error | Transaction of the test |
  |---|---|
  | nothing; a balanced `begin tran ... commit` in a procedure; a rollback to a savepoint | kept |
  | `commit` in the test; in a procedure; after `execute as` a user without rights | committed |
  | `commit`, then `begin tran`, `rollback`, an error with `XACT_ABORT ON` or a failed conversion | committed |
  | a handler with `rollback`; `XACT_ABORT ON`; a failed conversion; `rollback; begin tran; ...; commit` | rolled back |

- 2026-12-24, measured on SQL Server 2025 in Docker, 500 small tests per run, three runs: 3.8 to 4.0 ms per test without the marker, 4.5 to 4.9 ms with it.
- 2026-12-24, verified on PostgreSQL 18 (Npgsql 10.0.1): `pg_xact_status` gives `committed` for `commit`, `commit; begin` and `commit and chain` before the error, and `aborted` or `in progress` for a plain error, a savepoint and a `commit` in a procedure (`2D000`).
- Not covered by it on PostgreSQL (verified): `rollback; begin; insert ...; commit;` in the test and then the expected error. The transaction of DbLive is `aborted`, as after any error, and the row of the second transaction stays. On SQL Server nothing stays in this case.
- 2026-12-24, maintainer: use the approach that DbLive has already, the ID of the transaction before and after the script (`ExecuteGuardedAsync`). After an error the comparison alone does not answer:
  - SQL Server: the ID differs after a `COMMIT` and also after a handler with `rollback`, `XACT_ABORT ON` and a failed conversion (verified). A test that fails whenever the ID differs would fail on the errors that `expect` is made for. The marker answers alone (next note).
  - PostgreSQL: the check stands at the end of the script (`AddTransactionCheck`), and nothing at the end runs after an error. The same ID, asked with `pg_xact_status` after the error, is enough.
- 2026-12-24, asked by the maintainer: is the ID needed next to the marker? No, on SQL Server after an error: roll back, then look for the marker. Verified without the ID on the same 14 scripts, all right. The ID stays for a script without an error: the transaction has to go on then, so DbLive cannot roll it back to look, and the marker alone does not tell a transaction that is still open from a committed one. PostgreSQL needs the ID, for `pg_xact_status`, and no marker.
- Considered: a search for `commit` in the text of the test. It does not see a procedure, and it finds balanced transactions, strings and comments.
