---
type: bug
priority: medium
created: 2026-12-29
closed: 2026-12-31
---
# SQL Server: DbLive offers Msg 3930 as the error to expect, and the test then passes for any error

## Release note
None. `expect` is new in this release, and the release note of 0099-03 says it already.

## Problem
Found by the code review of 2026-12-29 before the release of 3.0.0. Verified on SQL Server 2025.

A procedure catches an error that dooms the transaction (any run-time error with `XACT_ABORT ON`, a failed conversion) and goes on in it, for example writes a log:

```sql
create or alter proc dbo.P @n int = 0 as
set nocount, xact_abort on;
begin try
  if @n = 0 throw 50001, 'boom', 1;
  throw 50002, 'quite another error', 1;
end try
begin catch
  insert into dbo.ErrorLog ( Text ) values ( error_message() );
  throw;
end catch
```

In the transaction of a SQL test the `insert` fails with Msg 3930, and `boom` is lost. That is a problem of the procedure and not of DbLive: a log of errors does not belong in a procedure, and its author made the trouble with the transaction (maintainer, 2026-12-31).

The problem of DbLive is what it said about it. It took 3930 for the error of the code and gave a line to paste:

| Test | Result before the fix |
| --- | --- |
| `select 'error' as expect; exec dbo.P;` | fails, and gives a line to paste with the text of Msg 3930: `The current transaction cannot be committed and cannot support operations that write to the log file. ...` |
| the pasted line, `exec dbo.P;` | passes |
| the pasted line, `exec dbo.P @n = 1;`, another error | **passes** |

So who followed the advice of DbLive got a test that passes for every error the procedure catches. The same with Msg 3931, when the `catch` rolls back to a savepoint.

## Where
- `src/DbLive.MSSQL/MsSqlDA.cs`: `IsCaughtUncommittableError` knew only Msg 3998, which does not come when the server ends the batch at 3930; `GetTestError`
- `src/DbLive/Deployers/Testing/UnitTestItemRunner.cs`, `CaughtUncommittableErrorMessage`

## Fix
Msg 3930 and 3931 are errors of a doomed transaction, as 3998 is: never an error to expect. The test fails with the message that DbLive has for 3998. The message says one thing for all cases: do not catch the error, let it reach the caller.

Not done, on purpose (maintainer, 2026-12-31):
- DbLive does not look for the error that the procedure caught, and does not skip 3930 to wait for the next one.
- No recipe for a log in a `catch` (roll back first, then write), in the message or in the docs.
- No difference between a log, DDL, `commit` and a savepoint.

## Docs to update
- `docs/llms/running-tests.md` §8.2, "An error that dooms the transaction"
- `docs/llms/test-failures.md` §17.2, the row with Msg 3998
- `docs/llms/writing-tests.md` §8.3, what the code does with the transaction
- `docs/unit-testing/index.md`, "Expected errors" and "Code that rolls back the transaction"
- the release note of 0099-03

## Done when
- [x] A procedure that writes in the `catch`, with and without a rethrow, one that writes after a failed conversion, and one that rolls back to a savepoint fail with the message of DbLive and without a line to paste: with `expect` alone, with `message`, with `code`, with `no-error`, and in `setup.test.sql`
- [x] The message does not tell a test that has `expect` to add one, and names the way out: the error reaches the caller
- [x] Docs updated

## Notes
- 2026-12-31, verified on SQL Server 2025, with `XACT_ABORT ON` and a `throw` in the `try`:

  | In the `catch`, before `throw` | The application, without a transaction | A test |
  | --- | --- | --- |
  | `insert` into a table, `create table #t`, `save transaction`, `commit` | the error of the code | 3930 |
  | `rollback transaction s` to a savepoint | the error of the code | 3931 |
  | `insert` into a table variable | the error of the code | the error of the code |
  | `if @@trancount > 0 rollback`, then `insert` | the error of the code | the error of the code |

- 2026-12-31, verified: a procedure that begins a transaction itself and writes in the `catch` before its rollback gives 3930 to the application too. The error of the code is lost there as well, so a test that cannot expect 3930 is right.
- 2026-12-31, verified: without a rethrow only 3930 comes, without 3998 after it.
- 2026-12-31, verified: with `XACT_ABORT OFF` and a failed conversion the error of the code comes after 3930 (3930, then 245). With `XACT_ABORT ON` it does not come at all, so skipping 3930 would help only here.
- The demo already has it this way: 1012 removed `uspLogError` and `dbo.ErrorLog` from AdventureWorks, the errors reach the caller.

## Result
- `MsSqlDA`: 3930 and 3931 count as the errors of a doomed transaction, alone too. `GetTestError` gives no error to expect for them.
- The message ends with `Do not catch it, let it reach the caller: an error log belongs in the application. A test states the error before the act: ...`. It is the same for 3998. A deployment keeps the text of the server, as before.
- Test: `SqlTestExpectedErrorTests.Error_of_a_doomed_transaction_cannot_be_expected`, four procedures with six tests each. It fails on the code before the fix.
- The release note of 0099-03 says which procedures a test with `expect` fails for.
