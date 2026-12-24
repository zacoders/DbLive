---
type: feature
priority: medium
created: 2026-12-24
closed: 2026-12-24
breaking: true
---
# Every SQL test states its check: the assert is mandatory

## Release note
**Every SQL test needs an assert, or `expect` when it expects an error.** A test with neither fails with `The test has no assert result set. ...`. Before, it passed when its script ran without an error, so a test that had lost its assert checked nothing: an `assert` column that is not the first one, a column without an alias on PostgreSQL (`select 'rows'::text`), an empty file. The new assert `no-error` is for a test that checks with `throw` or `raise exception`, or only that its script runs. Deployments do not run the tests, so nothing changes for them.

A result set after `no-error`, `has-rows`, `row-count=N`, `empty` or `single-row` fails the test too. These asserts compare no rows, so expected rows after them were ignored before.

To upgrade, run the tests. The message of each failed test says what to do:
- A test without an assert: add `select 'no-error' as assert;` at its end. A test that catches an error to check it is shorter with `expect` (see "A SQL test can expect an error"). When the message names a column that looks like the assert, correct that column instead: the test was meant to check something and did not.
- A result set after an assert that compares no rows: use `rows`, or remove the result set. When the assert stands before the act, move it after the act.

The error `... looks like an assert result set ...` of 2.0.0 is now a hint at the end of the message of a test without an assert.

## Goal
A test without an assert result set fails. A test that checks with `throw`, or only that its script runs, says so with an assert value of its own, `select 'no-error' as assert`. A test written wrong then fails at once with a clear message, instead of passing without a check.

## Problem
Before this task a test without an assert result set passes if its script runs without an error (`docs/llms-full.txt` §8.3), so any mistake that loses the assert result set leaves a test that checks nothing:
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
- The same asserts with a result set after them and none before: most likely the assert stands before the act, and the advice to use `rows` would be wrong. The message is another one: `No result set comes before the assert 'has-rows', but one comes after it. Put the assert after the act.` With `expect` before the act (0099-03) this mistake becomes more likely.
- No assert result set: the test fails with `The test has no assert result set. Add one, for example: select 'rows' as assert; a test that checks with throw: select 'no-error' as assert.` When a result set looks like a misplaced or misnamed assert, the message adds a hint that names its column. The test fails anyway, so the hint can look wider than the guard does now:
  - a column named `assert` that is not the first one (`select 5 as n, 'row-count=3' as assert`): it must be the first column;
  - a first column with a valid assert value under any name (`text` of `'rows'::text`, `result`), not only without a name or within two edits of `assert`: rename it to `assert`.
- An empty test file fails with the same message.
- `setup.test.sql` is not a test and needs no assert.
- A script that fails with an error fails with that error, as today: the check of the assert comes after it.

With 0099-03 a test with an `expect` result set states its check with it and needs no `assert`. Until then a test of an error catches it and ends with `no-error`.

## Where
- `src/DbLive/Deployers/Testing/AssertType.cs`, `AssertTypeExtensions.cs`: the value `no-error`. `AssertType.None` means "no assert result set" today; the new value is another one.
- `src/DbLive/Deployers/Testing/UnitTestResultChecker.cs`: `GetTestRunResults` (no assert, the typo guard), `ValidateTestResult` (a result set after the assert).

## Plan
- [x] The value `no-error`, the check for a missing assert with its hint, the check for a result set after an assert that compares no rows with its two messages, with unit tests
- [x] The SQL tests of the repository without an assert get `no-error` (found with a search on 2026-12-24, all of them):
  - `src/DbLive.Templates/templates/dblive/scripts/mssql/MyDb/Scripts/Tests/user-name-is-required.sql` and the same file of `postgresql`; their first comment says "Without an assert, the test passes when the script raises no error"
  - `src/Demo/DemoMSSQL/Scripts`: `Code/root.test.sql`, `Tests/root.test.sql`, `Tests/Common/admin-must-exists.test.sql`, `Tests/Common/t.select-from-new-tables.sql`, `Tests/Common/unique-user-name.test.sql`
  - `src/DbLive.Tests/Scripts/Tests/example.sql`, `src/DbLive.xunit.v3.Tests/Scripts/Tests/example.sql`
- [x] The C# tests (found with a prototype on 2026-12-24, Notes):
  - `Empty_test_passes` in `SqlTestResultSetTests` of both providers now expects a failure
  - `Setup_and_test_that_each_fit_into_UnitTestItemTimeout_pass_together` in `TransactionTimeoutTests` of both providers: its test gets `no-error`
  - `NoAssertColumn_NotLikeAssert_Valid` in `UnitTestResultCheckerAssertColumnTests` now expects a failure
  - `HasRows_Valid` in `UnitTestResultCheckerHasRowsTests` has a result set after `has-rows`: remove it, and add a test that such a result set fails
  - `PostgreSql_deploys_after_SQL_Server` in `SqlServerAndPostgreSqlInOneProcessTests`: its two tests get `no-error` (found while working, the prototype run counted it as one of the `DemoMSSQL` failures)
  - `SetProject_ReadsScriptsEmbeddedInAssembly` in `DbLiveBuilderExtensionsTests` compares the text of `example.sql`
  - `.github/scripts/package-tests.cs` needs no change: it runs the tests of the template
- [x] `src/Demo/DemoMSSQL/Scripts/Tests/Common/unique-user-name.test.sql` checked nothing when the insert succeeded (verified, Notes), and `no-error` alone would not change that. Its check now also fails when there was no error, and it ends with `no-error`. 0099-03 rewrites it with `expect`
- [x] Docs

## Docs to update
- `docs/llms-full.txt` §0 rule 8, §8.3 (no assert, typo guard, the table of assert values), §8.4 (custom check), §17 (the messages), §18.1 (the test of the template)
- `docs/unit-testing/index.md` ("Anatomy of a test", "Assertions", "Custom checks": "Without an assert result set, raise an error")
- `docs/gettingstarted.md` (the table of files: "A test of a data rule, without an assert")
- `README.md` (the table of assertions, the "_(no assert)_" row)
- `docs/llms.txt` (the list of assert values)

## Done when
- [x] A test without an assert and an empty test file fail on SQL Server and PostgreSQL, `no-error` works
- [x] A result set after `no-error`, `has-rows`, `row-count=N`, `empty` and `single-row` fails the test; when the assert stands before the act, the message says to move it
- [x] The message of a test without an assert points to an `assert` column that is not the first one, and to an assert value under another name
- [x] The SQL tests of the repository have an assert, all test projects and the package tests pass
- [x] Docs updated
- [x] The release note says what to do on the upgrade: add `select 'no-error' as assert;` to a test without an assert, use `rows` or remove the result set after an assert that compares no rows. It describes the change from 2.0.0: the typo guard is now only a hint in the message of a test without an assert

## Notes
- 2026-12-24: moved here from the section "Mandatory assert" of `0099-unit-testing-improvements.md`, so that it can be closed, with its release note, before the rest of #99.
- 2026-12-24: no SQL test in the repository has a result set after `has-rows`, `row-count=N`, `empty` or `single-row` (checked with a search).
- 2026-12-24, verified through `RunTestAsync` on SQL Server 2025 and PostgreSQL 18, before the change. These tests check nothing and pass:
  - on both: `assert` not in the first column, another alias (`'rows' as result`), a forgotten assert, an empty file, wrong expected rows after `has-rows` and after `single-row`;
  - on PostgreSQL: `select 'rows'::text` (on SQL Server the guard catches `cast('rows' as varchar(10))` without an alias);
  - on SQL Server: a `return` before the assert, and the pattern of `unique-user-name.test.sql` on a table without the unique index.
- 2026-12-24, verified: `has-rows` before the act already fails, with `Expected any rows, but empty result set received.`, which does not say that the assert is misplaced.
- 2026-12-24, a prototype (a test without an assert fails, a result set after `has-rows` or `row-count=N` fails) run on `DbLive.Tests`, `DbLive.MSSQL.Tests`, `DbLive.PostgreSQL.Tests`, `DbLive.xunit.v3.Tests` and the tests of `DemoMSSQL` and Chinook: 31 of 1245 tests failed. The causes are five SQL tests of `DemoMSSQL`, which several projects run, and the C# tests listed in Plan. Not run: the template, the package tests, AdventureWorks (its two SQL tests have an assert).
- 2026-12-24, considered and not proposed: a test without an assert fails only when it returns a result set (an empty file and a forgotten check after a procedure without a result set still pass); only a wider guard (a forgotten assert, a `return` before it and an empty file still pass); a setting that is off by default (does not help those who do not know it).
- 0099-05 (comparison page): its row about assertions says that every test states its check.
- 2026-12-24: the plan was to leave `unique-user-name.test.sql` to 0099-03. It would have failed in this commit, so its check is corrected here: `if @ErrorMessage is null or @ErrorMessage not like ...`.

## Result
- `UnitTestResultChecker`: a test without an assert result set fails, `no-error` passes when the script ran without an error, and a result set after an assert that compares no rows fails the test, with another message when the assert stands before the act. All three are an `InvalidAssertException`, as the other mistakes in an assert: the test is written wrong, its check did not fail.
- The typo guard is now the hint of the message. It takes an assert value in the first column under any name, so the edit distance is gone, and an `assert` column in any other position. `AssertType.None` is gone: every test has an assert.
- No change of the public API and of the `dblive` tables.
- SQL tests of `DemoMSSQL`, of the template and of the test projects have `no-error`.
- Tests: `UnitTestResultCheckerAssertColumnTests` (the messages, the hints, `no-error`), `UnitTestResultCheckerHasRowsTests`, and on both providers `SqlTestResultSetTests`: `Test_without_an_assert_fails_and_no_error_checks_for_an_error`, `Empty_test_fails`.
- Docs as listed, and `docs/llms.txt`.
