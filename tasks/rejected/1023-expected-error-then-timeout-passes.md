---
type: bug
priority: medium
created: 2026-12-29
rejected: 2026-12-29
---
# SQL Server: a test with `expect` passes although it ran out of time after the error

## Rejected
Maintainer, 2026-12-29: rejected. A test whose code goes on after the expected error and then hangs is the problem of its author. When either the error or the timeout can come first, the author sorts it out, not DbLive. The code and the docs stay as they are; a code review does not report it again.

## Problem
Found by a code review of the branch `more-test-frameworks`, after 1018 to 1022 were closed.

On SQL Server many errors do not end the batch: the statements after a violated constraint still run. When they run longer than `UnitTestItemTimeout`, the test must fail: the docs say that a timeout fails a test with `expect`. It passes when the statements after the error return result sets.

Verified on SQL Server 2025 with `UnitTestItemTimeout` of 3 seconds:

```sql
select 'error' as expect, 'CK_t_name' as message
insert into dbo.t values ( 1, '' )      -- violates CK_t_name
while 1=1 begin select 1 as a end
```

| After the error | Result |
| --- | --- |
| `while 1=1 begin select 1 as a end` | passes after 3.0 seconds |
| `waitfor delay '00:00:10'` | fails after 3.2 seconds with `Execution Timeout Expired. The script ran longer than its timeout of 00:00:03.` |

So a procedure that does not stop at its error and then hangs has a green test, which only takes as long as the timeout.

PostgreSQL stops a script at its first error, so it should not have this. Not tried.

`expect` is not released yet.

## Where
`src/DbLive.MSSQL/MsSqlDA.cs`, `QueryMultipleAsync`: the `using` of the reader (line 1219) and the `catch` blocks after it (lines 1233 to 1241).

The cause, read in the code and not verified: the error comes from `NextResultAsync` before the time is over. The `when` filters of the `catch` blocks run before the `using` closes the reader, so `cancellation.IsCancellationRequested` is still false, and the last block takes the error. Closing the reader then reads the rest of the script until the time is over, and that timeout is lost. With `waitfor` the server has not sent the error yet when the time is over, so the first block finds the timeout.

## Fix
In the last `catch` block the reader is closed. Check there whether the time ran out, and throw `scriptTimeout.Expired(e)` then.

- [ ] Which rule wins? `docs/llms/writing-tests.txt` §8.3 has both: "A timeout ... fail the test" and "One error per test, and nothing after it is checked". Proposal: the timeout fails the test, as it does with `waitfor`.

## Docs to update
None with the proposal: `docs/llms/writing-tests.txt` §8.3 and `docs/unit-testing/index.md` already say that a timeout fails the test.

## Done when
- [ ] A test with the expected error and an endless loop of `select` after it fails with `ExecutionTimeoutException`; integration test in `SqlTestExpectedErrorTests`, next to `Expected_error_of_a_test_that_ran_out_of_time_does_not_pass`, which has only the timeout without an error before it
- [ ] An expected error with short statements after it still passes

## Notes
- 2026-12-29, before the rejection, on a copy of the code with SQL Server 2025 and `UnitTestItemTimeout` of 3 seconds (verified):
  - The test passes whenever the error reaches the client before the time is over, not only when result sets follow it: also with `raiserror ... with nowait` and `waitfor`, and with an endless loop without a `select`.
  - The command timeout of SqlClient, not the token, ends the reading when the reader is closed, and it starts again there: with the error after 2 seconds the test passes after 5.
  - The check proposed under Fix is not reliable: 2 of 7 such tests still passed, because the reader closes at about the moment the token is cancelled. Reading the script to its end with the token after the error, then throwing the first error, failed all 7 after about 3 seconds.
  - PostgreSQL does not have it: the script stops at its first error.
- To check while fixing: what ends the reading when the reader is closed, the token of `ScriptTimeout` or the command timeout of SqlClient. If it is the command timeout, the token alone may not tell that the time ran out.
- `ExecuteUnlessTestAsync` (line 368) has the same `using` and `catch`. There the script fails either way, only with the error and not with the timeout.
