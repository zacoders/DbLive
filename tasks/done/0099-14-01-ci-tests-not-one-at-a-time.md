---
type: bug
priority: medium
created: 2026-12-25
closed: 2026-12-25
---
# CI runs the test projects in parallel, the comment says one at a time

## Release note
None. CI of this repository only.

## Problem
The comment of the step "Test" in `.github/workflows/cicd.yml` says "-m:1: one test project at a time, so one database container at a time", and `done/0096-194-flaky-mssql-drop-tests.md` lists that as done. The command has no `-m:1`: the commit of 0096-194 (64e0d09) added the comment only. So CI still runs the projects in parallel, with what 0096-194 wanted to end: tests that depend on time fail under the load, and a SQL Server container crashes at its start.

## Where
`.github/workflows/cicd.yml`, the step "Test".

## Fix
Decision of the maintainer, 2026-12-25 (chat): keep the projects in parallel and remove the comment. A container that crashes at its start costs a re-run of the job.

- [x] Remove the comment of the step "Test".
- [x] Correct `done/0096-194-flaky-mssql-drop-tests.md`, which says that CI runs one project at a time.

## Done when
- [x] `cicd.yml` and 0096-194 no longer say that CI runs the test projects one at a time

## Notes
From the logs of 39 runs of the step "Test" on CI, 2026-11-24 to 2026-11-26. Almost all of them are failed runs, so failures are rarer than these numbers say.

- Verified: 4 test projects ran at once in every run.
- The SQL Server 2025 container of `AdventureWorks.Tests` crashed at its start in 2 runs (45756652051, 45765416504), both times about 2.5 s after three other database containers were created at once. That the load is the cause is inferred.
- `-m:1` would not have helped most of the other failures: 46 of the 68 failed tests of `DbLive.MSSQL.Tests` failed when no other project was running. The most frequent ones were fixed in 0096-193 and 0096-194. `CommandTimeoutTests` failed in 5 runs, always without another project, and can fail again.
- After 0096-194 the step "Test" passed 5 times out of 5, in parallel.
- A failed test publishes nothing: the step is before the packages, the tag and the GitHub Release, so "Re-run failed jobs" builds the same commit with the same version. It takes about 5 minutes.
- Considered: `-m:1`. Verified with `--list-tests` that it runs the projects one after another. It would add about 2 minutes to every run (estimate from the logs).
- Take `-m:1` up again when containers crash at their start more often. `DemoMSSQL.MSTest.Tests`, one more project with SQL Server, has not run on CI yet.

## Result
The comment is removed, the `dotnet test` command is unchanged: CI runs the test projects in parallel. 0096-194 has a correction, and `ideas/tests-on-microsoft-testing-platform.md` points to this file. No tests: only a comment and task files changed.
