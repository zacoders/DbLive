---
type: feature
priority: medium
created: 2026-11-03
closed: 2026-12-27
---
# Unit testing improvements

## Release note
None. The parts of this task have release notes of their own.

## Goal
Rich tools for unit tests of database objects: assertions, tests of errors, more test frameworks, and tests that run in parallel without disturbing each other. A test isolates the object under test from its dependencies in plain SQL, in `setup.test.sql` (0099-01).

Tests are now written mostly by LLMs. Prefer what they already know: plain SQL over an API of our own (decision of the maintainer, 2026-12-23, in 0099-01).

## Tasks
- [x] `rejected/0099-01-test-helpers.md`: `dblive.FakeTable`, `dblive.SpyProcedure`, `dblive.FakeFunction`; rejected on 2026-12-23, the docs show how to replace dependencies in `setup.test.sql`
- [x] `0099-02-rows-unordered-assert.md`: `rows-unordered` and `rows-with-schema-unordered`, assertions that compare rows in any order
- [x] `0099-03-expected-error-tests.md`: testing that a procedure raises an error, the `expect` result set
- [x] `0099-03-01-commit-before-expected-error.md`: a test with `expect` that committed its transaction fails
- [x] `rejected/0099-04-several-assertions-per-test.md`: several assertions in one test; rejected on 2026-12-24, one `rows` already compares several result sets
- [x] `0099-05-database-on-its-own-verified.md`: the README and the docs say first what DbLive is for: a database developed on its own, every change verified
- [x] `0099-06-test-frameworks.md`: SQL tests on xUnit v3 (`DbLive.xunit.v3`) and MSTest (a recipe in the docs), over a core without a test framework; NUnit and TUnit only if a user needs them (0099-06-01 to 0099-06-05)
- [x] `0099-07-microsoft-extensions-logging.md`: DbLive logs to `Microsoft.Extensions.Logging`, with a minimum level for the console and the delegate (0099-07-01 and 0099-07-02 found on the way)
- [x] `0099-08-rerun-deadlocked-tests.md`: a test that fails while the tests run in parallel (deadlock) runs again, alone
- [x] `0099-08-01-tests-see-objects-of-other-tests.md`: a test that changes database objects runs alone, no other test sees them
- [x] `0099-08-02-one-test-at-a-time-by-default.md`: `NumberOfThreadsForTestsRun` is 1 by default
- [x] `0099-09-actual-rows-in-failed-tests.md`: a failed test says in one run everything needed to fix it: the rows and result sets that came, all differences, by column
- [x] `0099-10-connection-string-of-test-database.md`: C# tests connect to the test database
- [x] `0099-10-01-demo-change-quantity-loses-update.md`: a race in a procedure of the PostgreSQL demo
- [x] `rejected/0099-10-02-demo-add-order-exceeds-limit.md`: a race in a procedure of the SQL Server demo; rejected on 2026-12-25, the logic of a demo procedure is not that important
- [x] `0099-11-testing-recipes-missing-in-docs.md`: several result sets in one test, a test for every code object, running one test
- [x] `0099-12-mandatory-assert.md`: a test without an assert fails, the assert value `no-error`
- [x] `0099-13-demo-tests-on-xunit-v3.md`: the demo tests on xUnit v3, out of `DbLive.xunit.v3.Tests`
- [x] `0099-14-test-projects-on-xunit-v3.md`: DbLive's own test projects on xUnit v3
- [x] `0099-15-remove-dblive-xunit.md`: the package `DbLive.xunit` (xUnit v2) is removed
- [x] `0099-16-migration-tests.md`: a migration that moves data is tested on data prepared for it
- [x] `0099-17-drop-net8-and-net9.md`: the packages, the tests and the demos on `net10.0` only
- [x] `0099-17-01-array-with-null-text-on-net9.md`: on .NET 9 and later `rows` misses a difference in a PostgreSQL array of ranges with a NULL element
- [x] `0099-17-02-npgsql-11.md`: DbLive works with Npgsql 11, which resets the session inside a transaction; the minimum stays Npgsql 10
- [x] `0099-18-default-image-postgres-19.md`: the default PostgreSQL image is `postgres:19`
- [x] `0099-19-applied-versions-log-summary.md`: a summary of the applied migrations in the log instead of the list; in 3.0.0, not breaking
- [x] `rejected/0099-20-microsoft-extensions-logging-instead-of-serilog.md`: `Microsoft.Extensions.Logging` inside DbLive instead of Serilog; rejected on 2026-12-25, the maintainer likes the console output of Serilog
- [x] `0099-21-postgresql-error-detail-redacted.md`: on PostgreSQL an error has the detail of the server, and a failed SQL test its hint
- [x] `0099-22-mssql-script-ending-with-noexec-fails.md`: on SQL Server a script can end with `set noexec on`, and one that leaves `SHOWPLAN` on fails
- [x] `0099-23-postgresql-deployment-in-ambient-transaction-fails.md`: a deployment or the SQL tests inside the application's own `TransactionScope` fail at the start; on PostgreSQL the deployment was rolled back at the commit
- [x] `0099-24-postgresql-recreated-database-second-run-fails.md`: a regression on PostgreSQL, the test recipe of the 2.0.0 docs failed on its second run in one process; the fix is one open connection for a transaction and the connection string of the user as it is
- [x] `0099-25-postgresql-text-to-expect-names-database.md`: on PostgreSQL the `expect` line to paste no longer has the random name of the test database; on both providers the message says why the line is shorter than the text
- [x] `0099-26-schema-change-detector-quotes.md`: a test that changes objects runs alone also when its text has an apostrophe outside a plain string

Proposed order (2026-12-24): 0099-12, 0099-03, 0099-09. They are small, and every project needs them.

Ideas about tests, not decided yet:
- `tasks/ideas/migration-breaking-change-check.md`: a heuristic check that a release does not break the previous application (schema compare)
- `tasks/ideas/query-plan-tests.md`: a test fails when a procedure stops using an index

`tasks/rejected/undo-test-data-round-trip.md` (data checks through undo) was rejected on 2026-11-06 with undo scripts (0096-46).

## Release
3.0.0 (maintainer, 2026-12-24). It takes everything of #99 that makes a passing test fail, so that no other major version follows soon:
- a test without an assert fails (0099-12);
- a result set after `no-error`, `has-rows`, `row-count=N`, `empty` or `single-row` fails the test (0099-12);
- a first column named `expect` has a meaning of its own (0099-03);
- the package `DbLive.xunit` (xUnit v2) is removed (0099-15, maintainer, 2026-12-25);
- on .NET 9 and later, a PostgreSQL array of `tsrange` or `tstzrange` with a NULL element that differs in a fraction of a second (0099-17-01).

Other breaking changes that go with it, not about tests (maintainer, 2026-12-25), so that they do not need 4.0.0:
- the packages no longer target `net8.0` and `net9.0` (0099-17);
- the default PostgreSQL image is `postgres:19` (0099-18);
- on PostgreSQL a `SET` or a temporary table of a migration no longer reaches the next migration (0099-17-02, 0099-24; maintainer, 2026-12-27);
- in `Migrations/` a file `<version>.<name>.test.sql`, such as `005.phones.test.sql`, is a test of its version, no longer a migration (0099-16; maintainer, 2026-12-27);
- one strict format of file names: the type last, no short forms, an unknown type is an error, and the setting `TestFilePatterns` is removed (1001; maintainer, 2026-12-27);
- a script that returns the assert of a test, a test under a wrong name, fails the deployment (1002; maintainer, 2026-12-27).

Every merge to `main` is a release, so all of these are merged with one PR, whose title starts with `BREAKING CHANGE:`.

## Done when
- [x] Every task above closed, or its decision not to do it recorded in its Notes

## Notes
- 2026-11-03: the testing tasks found during #96 (outside review of 2026-10-31) moved here: 0096-29 → 0099-01, 0096-23 → 0099-02, 0096-24 → 0099-03, 0096-28 → 0099-04.
- 2026-11-08: the comparison page moved here too, 0096-21 → 0099-05 (decision of the maintainer: the page is mostly about tests). Before, it stayed under #96 as documentation.
- 2026-11-26: a review of the docs by an agent that played a new user (chat with the maintainer) ordered these tasks by what it would meet first in a project: the `error` assert (0099-03), the mandatory assert, rows in any order (0099-02), `SpyProcedure`, `FakeTable` (0099-01). Reasons: a test that a procedure rejects bad input is among the first tests of a project, and on SQL Server its `try`/`catch` patterns break on a `catch` that rolls back and on a doomed transaction; a PostgreSQL test with `select 'rows'::text` checks nothing and passes, and an agent makes that mistake; with a new database per test class and a rolled-back transaction per test, tests through the real tables are acceptable, so `FakeTable` is needed less often than the others. Input for the maintainer, not a decision.
- 2026-11-29: the idea `tasks/ideas/tests-without-xunit-v2.md` became 0099-06 (decision of the maintainer: a core without a test framework, then MSTest and xUnit v3 next to xUnit v2; NUnit and TUnit optional).
- 2026-12-23: the maintainer rejected the helpers (0099-01) in favor of plain SQL in `setup.test.sql`, described in the docs, and took the rerun of deadlocked tests into work (0099-08).
- 2026-12-24: an agent went through the testing features as a user, with test runs on SQL Server 2025 and PostgreSQL 18 (chat with the maintainer). The maintainer agreed to: 0099-09, 0099-10 and 0099-11 added, `message` of 0099-03 as a part of the text, 0099-04 rejected, NUnit and TUnit only if needed. The agent's view of the rest, not a decision: no new kinds of assert and no more work on parallel tests; the next large feature is a test of a migration on prepared data (`tasks/ideas/migration-step-tests.md`, Notes).
- 2026-12-25: the maintainer decided to remove `DbLive.xunit` and to move everything to xUnit v3 (0099-13 to 0099-15). Before, 0099-06 kept the package for xUnit v2.
- 2026-12-25: the maintainer named the main advantage of DbLive: the database is developed separately from the applications, and everything done to it is easy to verify. So 0099-05 is no longer a comparison page but the text that says this first, and the idea `tasks/ideas/migration-step-tests.md` became 0099-16: a data move is the one change that no test verifies.

## Result
Every part is closed or rejected (0099-01, 0099-04, 0099-06-04, 0099-06-05, 0099-10-02 and 0099-20 are rejected). What a user of the packages gets:
- **Assertions**: rows in any order, tests that expect an error, a mandatory assert, and a failed test that shows every difference with the rows that came.
- **Migrations**: a migration that moves data is tested on rows prepared for it.
- **Frameworks**: xUnit v3 and a recipe for MSTest, over types that need no test framework. `DbLive.xunit` (xUnit v2) is removed.
- **Parallel tests**: one at a time by default, a deadlocked test runs again alone, a test that changes objects runs alone.
- **Docs**: they say first what DbLive is for, a database developed on its own with every change verified.

Not released yet: "Release" above says what goes into 3.0.0 and how the PR is titled. The ideas `migration-breaking-change-check.md` and `query-plan-tests.md` stay in `tasks/ideas/`.
