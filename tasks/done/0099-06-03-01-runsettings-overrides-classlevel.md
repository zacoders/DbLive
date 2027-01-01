---
type: bug
priority: medium
created: 2026-12-25
closed: 2026-12-25
---
# `src/.runsettings` runs the SQL tests of the MSTest demo in parallel

## Release note
None. A test setting of the repository and a line in the MSTest recipe of the docs.

## Problem
In the Test Explorer of the IDE a SQL test of `DemoMSSQL.MSTest.Tests` failed with a deadlock: `Code/sales/AddOrder_rejects_order_over_limit.test.sql`, Msg 1205. In `dotnet test` and in CI all 15 tests pass.

`src/.runsettings` has `<MSTest><Parallelize>` with `MethodLevel`, and it overrides `[assembly: Parallelize(Scope = ExecutionScope.ClassLevel)]` of the project. So the 14 SQL tests run at once on one database. The section is from February 2026 (029beba) and did nothing until the first MSTest project (0099-06-03).

VS Code takes the file from `.vscode/settings.json`. `dotnet test` uses it only with `--settings`.

A user who has such a file gets the same deadlocks with the recipe of the docs.

## Where
- `src/.runsettings`
- The MSTest recipe: `docs/unit-testing/index.md`, `docs/llms-full.txt` §18.12

## Fix
- [x] Remove the `<MSTest>` section: `DemoMSSQL.MSTest.Tests` is the only MSTest project, and its attribute says what it needs. A comment in the file says why there is none.
- [x] The recipe says that a `.runsettings` file overrides the attribute, and what to do.

## Docs to update
- `docs/unit-testing/index.md` ("MSTest")
- `docs/llms-full.txt` §18.12

## Done when
- [x] `DemoMSSQL.MSTest.Tests` passes with `--settings src/.runsettings`, its SQL tests one at a time
- [x] Docs updated

## Notes
- Maintainer, 2026-12-25 (chat): remove the section, add the line to the recipe.
- Not related to 0099-13, during which it was found: that task did not change this project or the scripts of DemoMSSQL.
- **Verified 2026-12-25** (`MSTest` 4.5.3, `dotnet test`, SQL Server in Docker):
  - without `--settings`: 15 of 15, the SQL tests one at a time;
  - with the old `src/.runsettings`: the SQL tests all at once, the same test fails with Msg 1205;
  - `MethodLevel` in the attribute and `ClassLevel` in the file: one at a time, so the file wins in both directions;
  - `[DoNotParallelize]` on `SqlTests`, `MethodLevel` in the attribute and in the file: one at a time.

## Result
- `src/.runsettings` has no `<MSTest>` section. The code of the demo did not change, so it is still the recipe word for word.
- The recipe has the new line in both places.
- Tests: `DemoMSSQL.MSTest.Tests` with the new `src/.runsettings`, 15 of 15. Not checked: the Test Explorer of Visual Studio and of VS Code.
