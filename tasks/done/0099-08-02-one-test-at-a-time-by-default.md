---
type: feature
priority: medium
created: 2026-12-23
closed: 2026-12-23
---
# Run the SQL tests one at a time by default

## Release note
The deployment test (`[SqlDeployFact]`) and `RunAllTestsAsync` run the SQL tests one at a time by default, as `[SqlFact]` does: the default of `NumberOfThreadsForTestsRun` is 1, it was 10. Tests that share tables no longer deadlock, and a run with many deadlocks gets faster. Nothing to change on your side. If your project has many or long tests, set `"NumberOfThreadsForTestsRun": 10` in `settings.json` to run them in parallel as before.

## Goal
Each test runs in a `Serializable` transaction, and the user expects that tests do not disturb each other. With one thread this is simply true. In parallel it takes the measures of 0099-08 (a failed test runs again) and 0099-08-01 (tests that change objects run alone), and the first one costs time.

Decision of the maintainer, 2026-12-23: 1 by default. The measurements are in the Notes of `0099-08-01-tests-see-objects-of-other-tests.md`: a small test takes about 6 ms, so 300 of them lose about 1.4 s against 10 threads, and 40 tests that write to one table take 0.2 s instead of 4 to 12 s.

Not breaking: no test that passed fails now, only the time of a run changes.

## Docs to update
- `docs/llms-full.txt` §4 (order of the tests), §8.2, §8.5, §9, §11
- `docs/unit-testing/index.md` ("Isolation and parallelism", new section "Tests in parallel")
- `docs/project/configuration.md`

## Done when
- [x] The default is 1, with a unit test
- [x] The tests of the parallel run set the number of threads
- [x] Docs updated, the release notes of 0099-08 and 0099-08-01 corrected

## Result
- `DbLiveSettings.NumberOfThreadsForTestsRun` is 1. With one thread `UnitTestsRunner` does not split the tests and does not run a failed one again: they run in the order of the project, by relative path.
- Tests: `UnitTestsRunnerTests.By_default_the_tests_run_one_at_a_time_in_the_order_of_the_project`. `SqlTestsInParallelTests` of both providers set 10 threads.
