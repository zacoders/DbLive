---
type: feature
priority: medium
created: 2026-12-23
---
# Rerun SQL tests that failed because of the tests running in parallel

## Problem
`RunAllTestsAsync`, which the deployment test calls too, runs 10 tests at a time (`NumberOfThreadsForTestsRun`) in one database. A test can then fail only because of the others, a different one on every run:

- **Deadlock** (SQL Server Msg 1205, PostgreSQL `40P01`). Tests that write and read the same tables under `Serializable`, the default, and tests that change objects (`alter table`, `create or alter`) next to tests that use them.
- **`The definition of object 'SendEmail' has changed since it was compiled.`** (SQL Server Msg 2801). A test replaces a procedure (`docs/unit-testing/index.md`, "Replacing dependencies") while another test calls it.

Today the user sets `NumberOfThreadsForTestsRun` to 1, which gives up the parallel run for all tests, or takes an application lock in the `setup.test.sql` of every folder concerned.

## Where
- `src/DbLive/Deployers/Testing/UnitTestsRunner.cs`: the parallel run
- `src/DbLive/Deployers/Testing/UnitTestItemRunner.cs`, `src/DbLive/Testing/TestRunResult.cs`: the error of a test
- `src/DbLive/Adapter/IDbLiveDA.cs`, `src/DbLive.MSSQL/MsSqlDA.cs`, `src/DbLive.PostgreSQL/PostgreSqlDA.cs`: which errors come from other transactions

## Fix
The transaction of a test is always rolled back, so running the test again is safe. After the parallel run, `RunAllTestsAsync` runs the tests that failed with one of these errors again, one at a time, once. The result of the second run is the result of the test.

- Recognize the errors by number, not by text: 1205 and 2801 on SQL Server, `40P01` on PostgreSQL. `DbLiveSqlException.SqlError` is only text; the exception of the provider is the inner exception, so the data access of the provider decides. An error of `setup.test.sql` counts too.
- Log every test that runs again, with its path and error, and their number in the summary: a deadlock between ordinary tests can also be one of the application, and must not disappear silently.
- `RunTestAsync` (`[SqlFact]`) stays as it is: it runs the tests one by one.

Open questions:
- [ ] PostgreSQL `40001` (`could not serialize access ...`, possible under `Serializable`): rerun too? Not seen in the experiments.
- [ ] Code under test that catches the deadlock error: SQL Server has rolled the transaction back by then, so the test probably fails with `The transaction of the test ended before the test did` and not with 1205 (not verified). Can the runner recognize it?
- [ ] A test that waited for a lock until `UnitTestItemTimeout`: rerun too, or leave it, because the timeout may be its own?

## Docs to update
- `docs/llms-full.txt` §8.2 (last paragraph: deadlocks), §8.5 (parallel tests), §9 (`NumberOfThreadsForTestsRun`)
- `docs/unit-testing/index.md` ("Isolation and parallelism", "Tests that replace objects, in parallel"): the application lock becomes a way to make the run faster, not a must

## Done when
- [ ] Tests that failed with one of the errors run again, one at a time, with unit tests: passes the second time, fails the second time, another error is not run again
- [ ] Integration tests: SQL Server 1205 and 2801, PostgreSQL `40P01`
- [ ] The log names the tests that ran again
- [ ] Docs updated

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
