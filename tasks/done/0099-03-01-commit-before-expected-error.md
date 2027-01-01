---
type: bug
priority: medium
created: 2026-12-24
closed: 2026-12-24
---
# A test with `expect` passes although it committed its transaction

## Release note
A SQL test whose transaction was committed before an error, by the test, its `setup.test.sql` or the code they call, now says so. The message starts with `The transaction of the test ended before the test did: the test, its setup.test.sql or the code they call ran COMMIT, ...`, and the error follows it. Before, the test failed with the error alone, and nothing said that the committed rows stayed in the database, where other tests see them. On SQL Server the `COMMIT` can be in a procedure that commits the transaction of its caller. A test that expects the error (`expect`) fails the same way.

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
Both servers can tell a commit from a rollback (Notes, verified). Decisions of the maintainer, 2026-12-24:

- [x] **PostgreSQL**: after the error of a test, `rollback`, then `pg_xact_status(<id>)` on the same connection. DbLive already reads the ID of the transaction before the script. No second connection is needed.
- [x] **SQL Server** has no such function. A marker tells: `create table #dblive_transaction ( Id int )` in the transaction of the test, right before its script. A rollback removes the table, a commit keeps it.
  - In the same command as the read of the ID: about 0.6 ms per test, 1.4 ms as a command of its own (Notes).
  - The ID says whether to look at all: the same ID after the error means that the transaction is still open. With another one DbLive has already rolled back what was open (`EndTransactionGuardAsync`), and then it looks for the table.
  - One name for all tests: a table with one `#` belongs to its session, and each test has a connection of its own. The reset of the session drops a table that a commit kept, when the pool gives the connection to the next test.
  - It is in `tempdb`, needs no permission, and adds nothing to the database of the user.
- [x] The test fails with the message that its transaction ended before the test did, and the error of the script after it.
- [x] The comparison of the IDs after a script without an error stays as it is (`ExecuteGuardedAsync`).

Questions, answered by the maintainer on 2026-12-24:
- [x] The marker for every test, or only when the text of the test has the word `expect`? For every test: about 0.3 s for 500 tests, and no search for a word in the text.
- [x] A test without `expect` that committed and then failed: add to its error that the transaction was committed and rows stayed? Yes, the same check in the same place.
- [x] Do it before 3.0.0? Yes: after the release it would need `breaking: true`.

## Docs to update
- `docs/llms-full.txt` §0 rule 19, §8.2 (step 4, "A `COMMIT` before an error"), §8.3 ("Limits of `expect`": the limit removed), §17 (the message)
- `docs/unit-testing/index.md` ("Expected errors", "Code that rolls back the transaction")

## Done when
- [x] A test with `expect` that committed its transaction fails on SQL Server and PostgreSQL, also when a procedure committed it (SQL Server)
- [x] A test with `expect` still passes after a handler with `rollback`, `XACT_ABORT ON`, a failed conversion, a balanced `begin transaction ... commit` and a rollback to a savepoint
- [x] Integration tests on both providers, docs updated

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
- 2026-12-24, verified again through `RunTestAsync` before the fix, with 15 scripts on SQL Server 2025: 7 left rows, all with a `COMMIT` of the transaction of the caller. The usual code left nothing: `rollback; throw`, a log row written after the `rollback`, `XACT_ABORT ON`, balanced transactions, a failed conversion. The next test then failed with a primary key violation.
- 2026-12-24, measured on SQL Server 2025 in Docker, 300 small tests per run, the median of 7 runs with the variants in turn: 3.86 ms per test without the marker, 4.42 ms with it in the command that reads the ID, 5.23 ms with it in a command of its own.
- Considered: an extra `begin transaction` before the script of a test. It costs nothing, and a single `COMMIT` then commits nothing at all. It misses `commit; begin transaction`, a loop of `commit` and a `commit` followed by an error with `XACT_ABORT ON` (verified), and the code under test sees another `@@trancount`.
- 2026-12-24, verified: the marker works with memory-optimized tables, natively compiled procedures and the `Snapshot` level in the same transaction, on SQL Server 2017 too; `pg_xact_status` on PostgreSQL 13 too.
- 2026-12-24, verified: when tests run in parallel, the marker of one does not block the temporary tables of another. A scan of `tempdb.sys.tables` in a test waits for the other test, as it does for any temporary table that a test creates. By default the tests run one at a time.
- 2026-12-24, asked by the maintainer: can the same check cover a `setup.test.sql` that commits and then fails? Yes, and it does now. It was left out at first, because the setup file ran through the same method as a migration and nothing passed wrongly: `expect` does nothing in it. Without the check its error did not say that rows stayed. It costs another marker, only for a test with a setup file.

## Result
- `ExecuteGuardedAsync` of both data accesses has the parameter `findCommitBeforeError`, which only a SQL test and its `setup.test.sql` set (`ExecuteTestSetupAsync`, a new method of the data access for the setup file). When the script committed its transaction before the error, it throws `DbLiveTransactionEndedException` with the error in `ScriptError`. Migrations, code files and the other scripts work as before, without the marker.
- `UnitTestItemRunner` fails such a test with a message of its own (`TransactionCommittedMessage`) and the error of the server after it. It begins as the message of a test that ended its transaction without an error, but names only `COMMIT`: a test that expects its error may roll back.
- The data access makes the error of a test (`TestError`) where it runs the script, no longer around the whole method: an error of the connection is not one to expect.
- Tests: `Test_that_committed_its_transaction_before_the_error_fails` in `SqlTestExpectedErrorTests` of both providers (12 scripts on SQL Server, at `Serializable` and `Snapshot`; 7 on PostgreSQL), a test that commits and runs out of time, `Setup_file_that_committed_the_transaction_before_its_error_says_so`, new cases of `Expected_error_passes...` (a balanced commit, a rollback and then a commit, a rollback to a savepoint, a `commit` in a PostgreSQL procedure), and a unit test of the runner.
- All test projects and `mkdocs build --strict` pass. In the first full run one test of `DbLive.MSSQL.Tests` failed, `SessionStateTests.Isolation_level_of_a_migration_does_not_reach_the_next_scripts_in_the_deployment_transaction` with `Snapshot`: a migration that reads `sys.dm_exec_sessions` got Msg 3961 (`Snapshot isolation transaction failed in database 'master' ...`). The second full run passed (237 tests), and so did the class alone, three times. The cause is not found. It is not the marker: a migration has none, and a temporary table that another session creates in `tempdb` does not raise the error (verified).
