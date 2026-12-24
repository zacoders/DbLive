---
type: feature
priority: medium
created: 2026-11-03
breaking: true
---
# Unit testing improvements

## Goal
Rich tools for unit tests of database objects: assertions, tests of errors, more test frameworks, and tests that run in parallel without disturbing each other. A test isolates the object under test from its dependencies in plain SQL, in `setup.test.sql` (0099-01).

Tests are now written mostly by LLMs. Prefer what they already know: plain SQL over an API of our own (decision of the maintainer, 2026-12-23, in 0099-01).

## Tasks
- [x] `rejected/0099-01-test-helpers.md`: `dblive.FakeTable`, `dblive.SpyProcedure`, `dblive.FakeFunction`; rejected on 2026-12-23, the docs show how to replace dependencies in `setup.test.sql`
- [x] `0099-02-rows-unordered-assert.md`: `rows-unordered` and `rows-with-schema-unordered`, assertions that compare rows in any order
- [ ] `0099-03-expected-error-tests.md`: testing that a procedure raises an error
- [x] `rejected/0099-04-several-assertions-per-test.md`: several assertions in one test; rejected on 2026-12-24, one `rows` already compares several result sets
- [ ] `0099-05-comparison-and-tsqlt-page.md`: comparison page and "Coming from tSQLt"; its tSQLt rows follow the tasks above
- [ ] `0099-06-test-frameworks.md`: SQL tests on xUnit v3 and MSTest, over a core without a test framework; NUnit and TUnit only if a user needs them (0099-06-01 to 0099-06-05)
- [x] `0099-08-rerun-deadlocked-tests.md`: a test that fails while the tests run in parallel (deadlock) runs again, alone
- [x] `0099-08-01-tests-see-objects-of-other-tests.md`: a test that changes database objects runs alone, no other test sees them
- [x] `0099-08-02-one-test-at-a-time-by-default.md`: `NumberOfThreadsForTestsRun` is 1 by default
- [ ] `0099-09-actual-rows-in-failed-tests.md`: a failed test shows the actual rows when their number is wrong
- [ ] `0099-10-connection-string-of-test-database.md`: C# tests connect to the test database
- [ ] `0099-11-testing-recipes-missing-in-docs.md`: several result sets in one test, a test for every code object, running one test

Proposed order (2026-12-24): the mandatory assert, 0099-03, 0099-09. They are small, and every project needs them.

Ideas about tests, not decided yet:
- `tasks/ideas/migration-step-tests.md`: tests of a migration step on prepared data
- `tasks/ideas/migration-breaking-change-check.md`: a heuristic check that a release does not break the previous application (schema compare)

`tasks/rejected/undo-test-data-round-trip.md` (data checks through undo) was rejected on 2026-11-06 with undo scripts (0096-46).

## Mandatory assert
Every test states its check: a test without an assert result set fails. A test that checks with `throw`, or only that its script runs, says so with an assert value of its own, `select 'no-error' as assert`. A test written wrong then fails at once with a clear message, instead of passing without a check.

Decision of the maintainer, 2026-11-24: do it, in a release after 2.0.0, which has many changes already. This withdraws the rejection in `tasks/done/0096-11-demo-asstert-typo.md` (Notes, 2026-10-26), which may have been taken by accident.

Decision of the maintainer, 2026-12-24: the value is `no-error`, and the change goes into 3.0.0, without a release that only warns first. The PR title starts with `BREAKING CHANGE:`. 2.1.0 was considered the same day, because there are few users, and dropped: `docs/versioning.md` promises that a minor version breaks nothing, and an agent that updates to 2.1.0 would look for the cause of the failed tests in its own code.

3.0.0 takes everything of #99 that makes a passing test fail, so that no other major version follows soon:
- a test without an assert fails;
- a result set after `no-error`, `has-rows`, `row-count=N`, `empty` or `single-row` fails the test;
- a first column named `expect` has a meaning of its own (0099-03).

Today a test without an assert result set passes if its script runs without an error (`docs/llms-full.txt` §8.3), so any mistake that loses the assert result set leaves a test that checks nothing:
- An assert column that the typo guard does not catch: on PostgreSQL a cast, a function call, `case` or `coalesce` without an alias (`select 'rows'::text` returns a column `text`). 0096-172 narrowed the docs and left the gap.
- An empty test file, a placeholder for a test to write later: passes on both providers (0096-171).
- The guard is a heuristic with a false positive: a test without an assert whose act returns an unnamed string column with a value such as `rows` fails. With a mandatory assert the guard is only a hint in the message of a test without an assert, and the false positive goes away.
- Tests are written mostly by LLMs (Goal): one rule with a clear error is easier to follow than "an assert is optional, but a column that looks like one is an error".

0096-11 rejected it because tests that check with `throw` and smoke tests return no assert by design, so each would need a dummy assert, and existing tests would break on upgrade. Since then:
- The guard that 0096-11 chose instead has known gaps on PostgreSQL (0096-172), and an empty test passes (0096-171).
- The assert of a `throw` test is not a dummy: it says that the test checks with `throw`, which a reader and the runner now have to guess.
- The upgrade stays a cost, but a small one: the message of a failed test says what to add.

Sketch:
- A new assert value: the test passes when its script runs without an error. Result sets before it are ignored (a smoke test `select * from dbo.Orders`).
- A result set after `no-error`, `has-rows`, `row-count=N`, `empty` or `single-row` fails the test (maintainer, 2026-12-24): it is an expected result set, and the author meant another assert. The four that exist ignore it today, so a test with `has-rows` and expected rows after it passes whatever the rows are. The message names the assert: `The assert 'has-rows' compares no rows, but a result set comes after it. To compare rows use select 'rows' as assert, or remove the result set.`
- No assert result set: the test fails with `The test has no assert result set. Add one, for example: select 'rows' as assert; a test that checks with throw: select 'no-error' as assert.` When a result set looks like a misnamed assert, the message names its column, as the guard does now.
- An empty test file fails with the same message.
- `setup.test.sql` is not a test and needs no assert.
- Every test without an assert fails after the upgrade, and the message says what to add: `select 'no-error' as assert` keeps such a test as it was. The release note describes the change from 2.0.0: a test without an assert and an empty test file fail instead of passing, and the typo guard is only a hint in that message.

Open questions:
- [x] Make the assert mandatory? Yes, after 2.0.0 (maintainer, 2026-11-24).
- [x] The name of the value: `none`, `nothing`, `no-error`? `no-error` (maintainer, 2026-12-24): it says what the test checks and needs no docs to be understood.
- [x] A result set after this value: fail the test (it looks like an expected result set written by mistake)? Yes (maintainer, 2026-12-24).
- [x] The same for `has-rows`, `row-count=N`, `empty` and `single-row`? They ignore a result set after the assert today (from the code, `UnitTestResultChecker.ValidateTestResult`). Yes, in the same release (maintainer, 2026-12-24). No SQL test in the repository has one (checked with a search).
- [x] It is breaking, so by the PR title rule (`BREAKING CHANGE:`, "Releases" in `Development.md`) the release that brings it is 3.0.0. Straight there, or first a 2.x release that only logs a warning for a test without an assert? Straight there (maintainer, 2026-12-24, the decision above).

What it changes:
- 0099-03 (expected errors): the `throw` patterns end with the new value, or check the message with `rows` as the verified pattern in its Notes does. A test with the `expect` result set of 0099-03 states its check with it and needs no `assert`.
- 0099-05 (comparison page): the assertions row says that every test states its check; check what tSQLt does with a test without an assertion in its docs.
- Tests without an assert in the repository: the template `Tests/user-name-is-required.sql` (SQL Server and PostgreSQL, its comment says "Without an assert, the test passes ..."), `src/Demo/DemoMSSQL` (`Code/root.test.sql`, `Tests/root.test.sql`, `Tests/Common/admin-must-exists.test.sql`, `Tests/Common/t.select-from-new-tables.sql`, `Tests/Common/unique-user-name.test.sql`), `src/DbLive.Tests/Scripts/Tests/example.sql`, integration tests such as `SqlTestResultSetTests.Empty_test_passes`.
- Docs: `docs/llms-full.txt` §0 rule 8, §8.3 (no assert, typo guard), the template description; `docs/unit-testing/index.md` (Anatomy, "Without an assert result set, raise an error"); `README.md` (assertions table, the "_(no assert)_" row). A result set after an assert that compares no rows: `docs/llms-full.txt` §8.3 (the table of assert values), §17; `docs/unit-testing/index.md` ("Assertions").

## Done when
- [ ] Every task above closed, or its decision not to do it recorded in its Notes
- [x] Mandatory assert decided (maintainer, 2026-11-24: yes, after 2.0.0; 2026-12-24: `no-error`, in 3.0.0)
- [ ] Mandatory assert implemented with unit tests, the tests and docs listed under "Mandatory assert" updated
- [ ] A result set after `no-error`, `has-rows`, `row-count=N`, `empty` and `single-row` fails the test, with unit tests

## Notes
- 2026-11-03: the testing tasks found during #96 (outside review of 2026-10-31) moved here: 0096-29 → 0099-01, 0096-23 → 0099-02, 0096-24 → 0099-03, 0096-28 → 0099-04.
- 2026-11-08: the comparison page moved here too, 0096-21 → 0099-05 (decision of the maintainer: the page is mostly about tests). Before, it stayed under #96 as documentation.
- 2026-11-26: a review of the docs by an agent that played a new user (chat with the maintainer) ordered these tasks by what it would meet first in a project: the `error` assert (0099-03), the mandatory assert, rows in any order (0099-02), `SpyProcedure`, `FakeTable` (0099-01). Reasons: a test that a procedure rejects bad input is among the first tests of a project, and on SQL Server its `try`/`catch` patterns break on a `catch` that rolls back and on a doomed transaction; a PostgreSQL test with `select 'rows'::text` checks nothing and passes, and an agent makes that mistake; with a new database per test class and a rolled-back transaction per test, tests through the real tables are acceptable, so `FakeTable` is needed less often than the others. Input for the maintainer, not a decision.
- 2026-11-29: the idea `tasks/ideas/tests-without-xunit-v2.md` became 0099-06 (decision of the maintainer: a core without a test framework, then MSTest and xUnit v3 next to xUnit v2; NUnit and TUnit optional).
- 2026-12-23: the maintainer rejected the helpers (0099-01) in favor of plain SQL in `setup.test.sql`, described in the docs, and took the rerun of deadlocked tests into work (0099-08).
- 2026-12-24: an agent went through the testing features as a user, with test runs on SQL Server 2025 and PostgreSQL 18 (chat with the maintainer). The maintainer agreed to: 0099-09, 0099-10 and 0099-11 added, `message` of 0099-03 as a part of the text, 0099-04 rejected, NUnit and TUnit only if needed. The agent's view of the rest, not a decision: no new kinds of assert and no more work on parallel tests; the next large feature is a test of a migration on prepared data (`tasks/ideas/migration-step-tests.md`, Notes).
