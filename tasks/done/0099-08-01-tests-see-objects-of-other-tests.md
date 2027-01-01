---
type: bug
priority: high
created: 2026-12-23
closed: 2026-12-23
---
# SQL tests that run in parallel can see the database objects another test has replaced

## Release note
A SQL test no longer sees the database objects that another test has replaced, also with `NumberOfThreadsForTestsRun` above 1: `RunAllTestsAsync` and the deployment test (`[SqlDeployFact]`) then run a test that changes objects (`create`, `alter`, `drop`, `truncate`, `sp_refreshsqlmodule` in the test or in its `setup.test.sql`) alone, after the parallel tests. Before, on SQL Server, a test next to it could call the replaced procedure and fail, or pass, because of it. Nothing to change on your side; an application lock in `setup.test.sql` that kept such tests apart is no longer needed.

## Problem
DbLive runs each test in a `Serializable` transaction, so a user expects that no test sees the changes of another one. True for data, not for the definitions of objects. On SQL Server, while a test that replaced a procedure and called it is still open, the replacement also runs in other sessions. The test next to it gets a wrong result. Mostly it fails, and since 0099-08 it runs again alone; but it can also pass although it called the replacement, and nobody notices.

Found while working on 0099-08. The maintainer, 2026-12-23: a description in the docs is not enough, it needs a solution.

## Where
- `src/DbLive/Deployers/Testing/UnitTestsRunner.cs`: the parallel run
- `src/DbLive/Deployers/Testing/SchemaChangeDetector.cs`: new, finds the tests that change objects

## Fix
SQL Server cannot be told to isolate definitions, so the runner does not start such tests together. `RunAllTestsAsync` runs first the tests that change no objects, in parallel, then the tests that change objects, one at a time, then the failed tests of the parallel run once more (0099-08).

A test changes objects when its text or its `setup.test.sql` has `create`, `alter`, `drop`, `truncate`, `disable trigger`, `enable trigger` or `sp_rename`, outside a comment and not for a temporary table. By the text, not by a parser: a word too many only makes a test run alone.

The rejected 0099-01 had the same idea for tests that call its helpers ("Run alone"). It was rejected because of the helpers, not because of this.

## Docs to update
- `docs/llms-full.txt` §8.2 (order of the tests), §8.5 (the application lock is gone), §9, §11
- `docs/unit-testing/index.md` (new section "Tests that change database objects run alone" instead of "Tests that replace objects, in parallel")
- `docs/project/configuration.md` (`NumberOfThreadsForTestsRun`)

## Done when
- [x] A test that changes objects never runs next to another one, with unit tests
- [x] Integration test on SQL Server that fails without the fix
- [x] Docs updated

## Notes
- Verified with `SqlClient` alone, without DbLive, on SQL Server 2022 and 2025. Session 1 replaces a procedure in a transaction and does not end it:
  - Session 1 has not called it: session 2 waits for the lock.
  - Session 1 has called it: session 2 gets the result of the replacement, in `Serializable` and in `ReadCommitted`. After the rollback everybody gets the original again.
  - Only when the batch of session 2 begins with the `exec`. With another statement before it, session 2 waits for the lock (2025).
  - Probably the plan cache: it is shared by all sessions, and the plan of the replacement is found there before any lock is taken. Not verified.
- Verified, 5 sessions that replace and 5 that call, 8 seconds, SQL Server 2025: 931 of 8550 calls got the replacement in `Serializable`, 1035 of 9077 in `ReadCommitted`, 0 of 2055 with an application lock. The same with a row of a table instead of a procedure: 0 dirty reads of 3270.
- Not solved: a procedure under test that itself changes objects. The text of the test does not show it. `NumberOfThreadsForTestsRun: 1` helps.
- A dead end in the integration test: with the wait for the other test before the `exec` in the same file, the test passed without the fix, see the batches above. The wait is in its `setup.test.sql` now.
- One thread against ten, SQL Server 2025, `RunAllTestsAsync`, three runs each:

  | Tests | 1 thread | 10 threads |
  | --- | --- | --- |
  | 300 that call a procedure | 2.1, 1.7, 1.6 s | 0.6, 0.3, 0.2 s |
  | 300 that insert a row and read it by its key | 1.7, 1.6, 1.6 s | 0.6, 0.2, 0.2 s |
  | 40 that insert into one table without an index and count its rows | 0.2, 0.2, 0.2 s | 11.9, 4.0, 4.6 s (12 to 38 run again) |

  So 1 as the default of `NumberOfThreadsForTestsRun` would cost 300 small tests about 1.4 s, and save seconds and all deadlocks where tests share tables. Done in `0099-08-02-one-test-at-a-time-by-default.md`.

## Result
- `UnitTestsRunner.RunAllTestsAsync` splits the tests with `SchemaChangeDetector.ChangesObjects`. A test that ran alone and failed does not run again.
- Tests: `SchemaChangeDetectorTests`; `UnitTestsRunnerTests.Tests_that_change_objects_never_run_next_to_another_test`; `SqlTestsInParallelTests.Test_does_not_see_a_procedure_that_another_test_has_replaced` on SQL Server, which gets 7 instead of 20 without the fix.
