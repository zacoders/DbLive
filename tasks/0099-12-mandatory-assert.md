---
type: feature
priority: medium
created: 2026-12-24
breaking: true
---
# Every SQL test states its check: the assert is mandatory

## Goal
A test without an assert result set fails. A test that checks with `throw`, or only that its script runs, says so with an assert value of its own, `select 'no-error' as assert`. A test written wrong then fails at once with a clear message, instead of passing without a check.

## Problem
Today a test without an assert result set passes if its script runs without an error (`docs/llms-full.txt` §8.3), so any mistake that loses the assert result set leaves a test that checks nothing:
- An assert column that the typo guard does not catch: on PostgreSQL a cast, a function call, `case` or `coalesce` without an alias (`select 'rows'::text` returns a column `text`). 0096-172 narrowed the docs and left the gap.
- An empty test file, a placeholder for a test to write later: passes on both providers (0096-171).
- The guard is a heuristic with a false positive: a test without an assert whose act returns an unnamed string column with a value such as `rows` fails. With a mandatory assert the guard is only a hint in the message of a test without an assert, and the false positive goes away.
- Tests are written mostly by LLMs: one rule with a clear error is easier to follow than "an assert is optional, but a column that looks like one is an error".

A test can also have an assert and expected rows that nobody compares: `has-rows`, `row-count=N`, `empty` and `single-row` ignore a result set after the assert (from the code, `UnitTestResultChecker.ValidateTestResult`), so a test with `has-rows` and expected rows after it passes whatever the rows are.

## Decision
- 2026-11-24, maintainer: make the assert mandatory, in a release after 2.0.0, which has many changes already. This withdraws the rejection in `tasks/done/0096-11-demo-asstert-typo.md` (Notes, 2026-10-26), which may have been taken by accident.
- 2026-12-24, maintainer: the value is `no-error`. It says what the test checks and needs no docs to be understood (`none` and `nothing` were the other names).
- 2026-12-24, maintainer: a result set after `no-error`, `has-rows`, `row-count=N`, `empty` or `single-row` fails the test. It is an expected result set, and the author meant another assert.
- 2026-12-24, maintainer: in 3.0.0, without a release that only warns first. 2.1.0 was considered the same day, because there are few users, and dropped: `docs/versioning.md` promises that a minor version breaks nothing, and an agent that updates to 2.1.0 would look for the cause of the failed tests in its own code. What else 3.0.0 takes: "Release" in `0099-unit-testing-improvements.md`.

0096-11 rejected it because tests that check with `throw` and smoke tests return no assert by design, so each would need a dummy assert, and existing tests would break on upgrade. Since then:
- The guard that 0096-11 chose instead has known gaps on PostgreSQL (0096-172), and an empty test passes (0096-171).
- The assert of a `throw` test is not a dummy: it says that the test checks with `throw`, which a reader and the runner now have to guess.
- The upgrade stays a cost, but a small one: the message of a failed test says what to add.

## Design
- `no-error`: the test passes when its script runs without an error. Result sets before it are ignored (a smoke test `select * from dbo.Orders`).
- A result set after `no-error`, `has-rows`, `row-count=N`, `empty` or `single-row` fails the test. The message names the assert as the test wrote it: `The assert 'has-rows' compares no rows, but a result set comes after it. To compare rows use select 'rows' as assert, or remove the result set.`
- No assert result set: the test fails with `The test has no assert result set. Add one, for example: select 'rows' as assert; a test that checks with throw: select 'no-error' as assert.` When a result set looks like a misnamed assert, the message names its column, as the guard does now.
- An empty test file fails with the same message.
- `setup.test.sql` is not a test and needs no assert.
- A script that fails with an error fails with that error, as today: the check of the assert comes after it.

With 0099-03 a test with an `expect` result set states its check with it and needs no `assert`. Until then a test of an error catches it and ends with `no-error`.

## Where
- `src/DbLive/Deployers/Testing/AssertType.cs`, `AssertTypeExtensions.cs`: the value `no-error`. `AssertType.None` means "no assert result set" today; the new value is another one.
- `src/DbLive/Deployers/Testing/UnitTestResultChecker.cs`: `GetTestRunResults` (no assert, the typo guard), `ValidateTestResult` (a result set after the assert).

## Plan
- [ ] The value `no-error`, the check for a missing assert, the check for a result set after an assert that compares no rows, with unit tests
- [ ] The SQL tests of the repository without an assert get `no-error` (found with a search on 2026-12-24, all of them):
  - `src/DbLive.Templates/templates/dblive/scripts/mssql/MyDb/Scripts/Tests/user-name-is-required.sql` and the same file of `postgresql`; their first comment says "Without an assert, the test passes when the script raises no error"
  - `src/Demo/DemoMSSQL/Scripts`: `Code/root.test.sql`, `Tests/root.test.sql`, `Tests/Common/admin-must-exists.test.sql`, `Tests/Common/t.select-from-new-tables.sql`, `Tests/Common/unique-user-name.test.sql`
  - `src/DbLive.Tests/Scripts/Tests/example.sql`, `src/DbLive.xunit.v3.Tests/Scripts/Tests/example.sql`
- [ ] The C# tests that run a SQL test without an assert: `Empty_test_passes` in `SqlTestResultSetTests` of both providers now expects a failure, `NoAssertColumn_NotLikeAssert_Valid` in `UnitTestResultCheckerAssertColumnTests`; the SQL in the strings of the other tests in `src/DbLive.MSSQL.Tests`, `src/DbLive.PostgreSQL.Tests` and `src/DbLive.Tests`, and in `.github/scripts/package-tests`, was not searched: the test runs show it
- [ ] `src/Demo/DemoMSSQL/Scripts/Tests/Common/unique-user-name.test.sql` checks nothing when the insert succeeds. 0099-03 rewrites it with `expect`; here it only gets `no-error`
- [ ] Docs

## Docs to update
- `docs/llms-full.txt` §0 rule 8, §8.3 (no assert, typo guard, the table of assert values), §8.4 (custom check), §17 (the messages), §18.1 (the test of the template)
- `docs/unit-testing/index.md` ("Anatomy of a test", "Assertions", "Custom checks": "Without an assert result set, raise an error")
- `docs/gettingstarted.md` (the table of files: "A test of a data rule, without an assert")
- `README.md` (the table of assertions, the "_(no assert)_" row)

## Done when
- [ ] A test without an assert and an empty test file fail on SQL Server and PostgreSQL, `no-error` works
- [ ] A result set after `no-error`, `has-rows`, `row-count=N`, `empty` and `single-row` fails the test
- [ ] The SQL tests of the repository have an assert, all test projects and the package tests pass
- [ ] Docs updated
- [ ] The release note says what to do on the upgrade: add `select 'no-error' as assert;` to a test without an assert, use `rows` or remove the result set after an assert that compares no rows. It describes the change from 2.0.0: the typo guard is now only a hint in the message of a test without an assert

## Notes
- 2026-12-24: moved here from the section "Mandatory assert" of `0099-unit-testing-improvements.md`, so that it can be closed, with its release note, before the rest of #99.
- 2026-12-24: no SQL test in the repository has a result set after `has-rows`, `row-count=N`, `empty` or `single-row` (checked with a search).
- 0099-05 (comparison page): its row about assertions says that every test states its check.
