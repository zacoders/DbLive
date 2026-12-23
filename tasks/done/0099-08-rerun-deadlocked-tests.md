---
type: feature
priority: medium
created: 2026-12-23
closed: 2026-12-23
---
# Run a failed SQL test again, alone, when the tests run in parallel

## Release note
A SQL test no longer fails the deployment test (`[SqlDeployFact]`) or `RunAllTestsAsync` only because other tests ran at the same time, for example with a deadlock. Every test that fails in the parallel run runs once more after the others, alone, and the second result counts. The first failure stays in the log as a warning (`FAILED in parallel with other tests, will run again alone: ...`). Nothing to change on your side: application locks in `setup.test.sql` and `"NumberOfThreadsForTestsRun": 1` still work, and are now only a way to make a run with many conflicts faster. A test that really fails now runs twice.

## Problem
`RunAllTestsAsync`, which the deployment test calls too, runs 10 tests at a time (`NumberOfThreadsForTestsRun`) in one database. A test could then fail only because of the others, a different one on every run:

- **Deadlock** (SQL Server Msg 1205, PostgreSQL `40P01`). Tests that write and read the same tables under `Serializable`, the default, and tests that change objects (`alter table`, `create or alter`) next to tests that use them.
- **`The definition of object 'SendEmail' has changed since it was compiled.`** (SQL Server Msg 2801). A test replaces a procedure (`docs/unit-testing/index.md`, "Replacing dependencies") while another test calls it.
- **A wrong result without any error** (SQL Server, found while working). The test runs the replaced procedure of another test, see Notes.

The user had to set `NumberOfThreadsForTestsRun` to 1, which gives up the parallel run for all tests, or take an application lock in the `setup.test.sql` of every folder concerned.

## Where
- `src/DbLive/Deployers/Testing/UnitTestsRunner.cs`: the parallel run

## Fix
The transaction of a test is always rolled back, so running the test again is safe. After the parallel run, `RunAllTestsAsync` runs every test that failed again, one at a time, once. The result of the second run is the result of the test.

- Any failed test, whatever its error (decision of the maintainer, 2026-12-23). The first plan was to recognize the errors by number, in the data access of each provider. That is more code and misses failures: see Notes.
- The first failure is logged as a warning with its path and error, and the number of tests that passed only alone after the summary: a deadlock between ordinary tests can also be one of the application, and must not disappear silently.
- No second run when nothing ran in parallel: `NumberOfThreadsForTestsRun` is 1, or the project has one test.
- `RunTestAsync` (`[SqlFact]`) stays as it is: it runs the tests one by one.
- No setting. A user who wants a faster run has the application lock and `NumberOfThreadsForTestsRun`.

Open questions of the first plan, all closed by running every failed test again:
- [x] PostgreSQL `40001` (`could not serialize access ...`): runs again like any other error.
- [x] Code under test that catches the deadlock error: the test fails with `The transaction of the test ended before the test did`, not with 1205 (verified, now an integration test), and runs again.
- [x] A test that waited for a lock until `UnitTestItemTimeout`: runs again. A test that is slow by itself takes its timeout twice.

## Docs to update
- `docs/llms-full.txt` §8.2 (a failed test runs again), §8.5 (parallel tests), §9 (`NumberOfThreadsForTestsRun`), §11 (`RunAllTestsAsync`)
- `docs/unit-testing/index.md` (new section "A failed test runs again, alone"; "Tests that replace objects, in parallel": the application lock becomes a way to make the run faster, not a must)
- `docs/project/configuration.md` (`NumberOfThreadsForTestsRun`)

## Done when
- [x] Tests that failed in the parallel run run again, one at a time, with unit tests: passes the second time, fails the second time, no second run without a parallel one
- [x] Integration tests with a deadlock: SQL Server (also caught by the code under test) and PostgreSQL
- [x] The log names the tests that ran again
- [x] Docs updated

## Notes
- 2026-12-23, decision of the maintainer: do it. Found while deciding 0099-01 (`rejected/0099-01-test-helpers.md`); useful without it as well, because ordinary tests deadlock too.
- 2026-12-23, verified with a prototype on SQL Server 2022: `RunAllTestsAsync`, 10 threads, 5 runs of each row. "Replacing tests" switch off the constraints of a table and replace a procedure in `setup.test.sql`; "ordinary tests" use the same table and procedure.

  | Tests | Now: failed | With the rerun: failed | Run again |
  | --- | --- | --- | --- |
  | 20 replacing + 20 ordinary, `Serializable` | 6 to 10 of 40 | 0 | 7 to 9 |
  | 20 replacing + 20 ordinary, `ReadCommitted` | 7 to 18 of 40 | 0 | 7 to 10 |
  | The same, only the procedure is replaced, `Serializable` | 5 to 14 of 40 (Msg 2801) | 0 | 2 to 12 |
  | 20 ordinary tests that insert into and read one table without an index, `Serializable` | 17 to 19 of 20 | 0 | 17 to 18 |

- The deadlocks cost time, also with the rerun: 1.3 to 1.6 s for a run of 40 tests, the first run 4 to 10 s, against 0.3 s with an application lock (no deadlocks) and 0.4 s with one thread.
- PostgreSQL 18, verified: tests that replace a procedure and set `session_replication_role` do not disturb the ordinary ones (10 runs of 39 tests). A test with `alter table ... drop constraint` next to them does: `40P01`.
- 2026-12-23, decision of the maintainer: run every failed test again instead of recognizing the errors. A user who wants more can always use locks in the setup.
- Verified on SQL Server 2025 with the final code, 20 replacing + 20 ordinary tests, `Serializable`, 5 runs of each row:

  | Tests | Before: failed | Now: failed | Run again |
  | --- | --- | --- | --- |
  | The procedure is replaced | 14 to 18 of 40 | 0 | 17 to 18 |
  | The same, and the constraints are switched off | 17 to 19 of 40 | 0 | 17 to 18 |

  The time did not grow: about 1.9 s and 2.4 s a run, before and now; the first run 5 to 11 s.
- Verified on SQL Server 2025: a test can get a wrong result instead of an error. 20 tests replace a procedure that returns 20 with one that returns 7, 20 others only call it: in the first runs on a new database 1 to 4 of the others got 7, the procedure that another test had replaced and not committed. They fail on the assertion, so recognizing the errors by number would miss them. Msg 2801 did not appear in this experiment (85 runs).
- What the second run cannot find: a test that called the replaced procedure and passed all the same. Only a lock keeps the two kinds of tests apart.
- Verified: a test that commits its rows fails first with `The transaction of the test ended before the test did` and the second time with `Violation of PRIMARY KEY constraint`. So the first error goes to the log when it happens, not only when the second run passes.
- The integration tests make the deadlock certain, not likely: the two tests wait for each other through a sequence, which is not rolled back, so the run alone does not wait. Their assertion reads no table: with a `select` from the tables of the deadlock after the `catch`, the test was once the victim of a second deadlock and failed with 1205 instead of the expected error.

## Result
- `UnitTestsRunner.RunAllTestsAsync` collects the tests that failed in the parallel run and runs them again one at a time, sorted by path. Counts and `UnitTestsFailedException` come from the second result. No change in the providers and in the public API.
- Tests: four new ones in `UnitTestsRunnerTests`; `ParallelTestsRerunTests` for SQL Server (the deadlock fails the test, and the code under test catches it) and PostgreSQL. All three cases fail with the old runner.
