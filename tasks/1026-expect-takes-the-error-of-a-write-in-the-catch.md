---
type: bug
priority: high
created: 2026-12-29
---
# SQL Server: `expect` takes Msg 3930 for the error of the code, and then passes for any error

## Problem
Found by the code review of 2026-12-29 before the release of 3.0.0. All verified on SQL Server 2025 with DbLive of this branch.

A procedure that logs its error in the `catch` and rethrows it, a common pattern:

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

The application, which calls it without a transaction, gets `boom`, and the row is in the log. In the transaction of a SQL test the `insert` fails with Msg 3930, and `boom` is lost. DbLive takes 3930 for the error of the code:

| Test | Result |
| --- | --- |
| `select 'error' as expect; exec dbo.P;` | fails, and gives a line to paste with the text of Msg 3930: `The current transaction cannot be committed and cannot support operations that write to the log file. ...` |
| the pasted line, `exec dbo.P;` | passes |
| the pasted line, `exec dbo.P @n = 1;`, another error | **passes** |
| `'boom' as message`, `exec dbo.P;` | fails with `The test raised another error than the expected one`, code 3930, and nothing about the cause |
| `exec dbo.P; select 'no-error' as assert;` | fails with the bare text of Msg 3930 |

So who follows the advice of DbLive gets a test that passes for every error the procedure catches.

The same comes:
- after a failed conversion with `XACT_ABORT OFF`: 3930;
- when the `catch` rolls back to a savepoint: Msg 3931, `The current transaction cannot be committed and cannot be rolled back to a savepoint. ...`.

DbLive has a message for this case, `CaughtUncommittableErrorMessage`, without a line to paste. It recognizes the case by Msg 3998 alone, which does not come when the `catch` ends with an error.

## Where
- `src/DbLive.MSSQL/MsSqlDA.cs:1056`, `IsCaughtUncommittableError`: only 3998. Used at 351 and 1246.
- `src/DbLive.MSSQL/MsSqlDA.cs:1103`, `GetTestError`: 3930 counts only together with 3998; 3931 is not there.
- `src/DbLive/Deployers/Testing/UnitTestItemRunner.cs:29`, the message.

## Fix
`IsCaughtUncommittableError` is true for 3930 and 3931 too, also without 3998. SQL Server raises both only in a transaction that an earlier error doomed, and only a `catch` goes on in one. Then `GetTestError` gives no error to expect, and the test fails with the message of DbLive.

- [ ] What does the message advise? It ends with "Do not catch it in the test, state it before the act: `select 'error' as expect ...`", and here the test has `expect` already. Proposal: when the code writes in its `catch`, roll back first: `if @@trancount > 0 rollback; insert into dbo.ErrorLog ...; throw;`. With it the test with `'boom' as message` passes (verified). The row of the log then stays in the test database (1009).
- [ ] A procedure that begins a transaction itself and writes in the `catch` before its rollback should give 3930 to the application too (not run). A test can then not expect this error, as it cannot expect 3998 now. Is that right?

## Docs to update
- `docs/llms/running-tests.txt` §8.2, "An error that dooms the transaction"
- `docs/llms/test-failures.txt` §17.2, the row with Msg 3998
- `docs/unit-testing/index.md:163` ("`XACT_ABORT ON` and a failed conversion all work") and `:554`

## Done when
- [ ] The three procedures (a write in the `catch`, a failed conversion, a savepoint) fail with the message of DbLive and without a line to paste: with `expect` alone, with `message`, with `no-error`, and in `setup.test.sql`
- [ ] The same for a procedure that writes in the `catch` and does not rethrow, with `expect` before the act: after a result set SqlClient throws at the first error, so 3998 may not come after 3930 (not run)
- [ ] The questions above are answered
- [ ] Docs updated

## Notes
- `expect` is new in this release (0099-03), and its notes know 3930 only together with 3998.
