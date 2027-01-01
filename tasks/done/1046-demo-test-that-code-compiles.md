---
type: chore
priority: low
created: 2027-01-01
closed: 2027-01-01
---
# Demo DemoMSSQL: one test that all code objects still compile

## Release note
None. Docs and demo project. That a test with `sp_refreshsqlmodule` runs alone is in the note of 0099-08-01, which is not released yet.

## Problem
A breaking script can drop a column that a procedure still reads. SQL Server does not complain, and the first call fails in production. Today only a test that calls the object finds it, and only when it reaches the branch with the column.

One SQL test can check every procedure, function, view and trigger of the project at once. It runs none of them, so it needs no parameters.

## Where
- `src/Demo/DemoMSSQL/Scripts/Tests/code-compiles.test.sql`
- `src/DbLive/Deployers/Testing/SchemaChangeDetector.cs`: the tests that do not run next to another one

## Fix
The test calls `sp_refreshsqlmodule` for every object in `sys.sql_modules` that is not schema-bound. It collects the errors and fails with the list: the type of the object, its name, the error.

```
SQL_STORED_PROCEDURE [dbo].[Broken_Proc]: Invalid column name 'Name'.
VIEW [dbo].[Broken_View]: Invalid column name 'Name'.
```

It does not replace the tests that call the objects (rule 23 of `docs/llms.txt`), see the limits in Notes.

- [x] Does the test become a recipe in the docs? Yes (maintainer, 2027-01-01), the demo file as it is, with its limits.
- [x] `SchemaChangeDetector` knows `sp_refreshsqlmodule` (maintainer, 2027-01-01): with `NumberOfThreadsForTestsRun` above 1 the test runs alone.
- [x] The same for PostgreSQL? No (maintainer, 2027-01-01). It needs the extension `plpgsql_check`, which the image `postgres:18` does not have.

## Docs to update
- `docs/examples/index.md`, "Worth a look in DemoMSSQL"
- `docs/unit-testing/index.md` ("All code still compiles", "Where tests live") and `docs/llms/writing-tests.md` §8.1: the recipe
- `docs/unit-testing/index.md` ("Tests that change database objects run alone") and `docs/llms/running-tests.md` §8.2: `sp_refreshsqlmodule`
- `Development.md`: how the page gets the script

## Done when
- [x] The test finds a missing column in a procedure, a function, a view and a trigger
- [x] The failed test shows the type and the name of every broken object
- [x] The tests of the demo projects pass
- [x] The questions above are answered
- [x] A test with `sp_refreshsqlmodule` does not run next to another one, with a unit test
- [x] Docs updated

## Notes
- `done/0099-11-testing-recipes-missing-in-docs.md` does not propose such a check inside the deployment test of DbLive. This is a test of the project: no change in DbLive, and a project that does not want it has no such file.
- What `sp_refreshsqlmodule` finds, verified on SQL Server 2025:

| Error | Found |
| --- | --- |
| a missing column, also in a branch that does not run | yes |
| a missing table in a view or an inline table-valued function | yes |
| a missing table, function or procedure in a procedure | no |
| a missing column in a statement with a temporary table | no |
| dynamic SQL, wrong parameters of a called procedure | no |

- 2027-01-01, decision of the maintainer: no check of `sys.sql_expression_dependencies`. It finds the missing tables, functions and procedures, but gave false positives on a database of the maintainer (which ones is not written down). Those reproduced here, on SQL Server 2025: `inserted` and `deleted` in a trigger, a method of an `xml` column, `exec` of a procedure without its schema, and a procedure that names a table on purpose, such as `drop table if exists dbo.Legacy`. A condition excludes all but the last one.
- The test ends with `throw`, not with `assert = 'empty'` over a table of errors. A failed `sp_refreshsqlmodule` rolls back the transaction of the test, and then DbLive reports `The transaction of the test ended before the test did: ...` without the list (verified).
- Other ways, verified on the same set of procedures:
  - `set showplan_all on`, then `exec` without parameters: finds missing tables, and a missing column next to a temporary table too. It has to be alone in its batch, and a SQL test is one batch, so it needs a C# test. It calls procedures only, and `select ... into #t` is a false positive.
  - `sys.dm_exec_describe_first_result_set_for_object`: misses a missing table in a branch, and fails on temporary tables.
  - `set fmtonly on`: deprecated, finds nothing when a parameter is not given, and fails on temporary tables.
- PostgreSQL 18 with the package `postgresql-18-plpgsql-check`: the same kind of test passes on Demo.PostgreSQL.Chinook and finds missing tables, columns and functions. A temporary table that the function creates is a false positive.
- Why the detector: `sp_refreshsqlmodule` holds a `Sch-M` lock on the object until the end of the transaction, as `alter` does. Verified on SQL Server 2025 with `RunAllTestsAsync` on 10 threads, three runs each: 200 procedures, a trigger, and 12 tests that write the table of the trigger and call the procedures. Before the change 3, 6 and 7 of the 12 tests were deadlock victims and ran again, 2.5 to 11.8 seconds a run. After it none, 0.6 to 0.75 seconds. Without the trigger the tests only waited.
- The recipe through the deployment test (verified): it passes after the release, and fails after a breaking script that drops a column which a procedure and a view still read. Renamed (`sp_rename`) and encrypted objects are no false positives (verified). 1000 small procedures take about 1 second.
- The page includes the demo file when the site is built (`pymdownx.snippets`), so there is no copy to keep the same. `docs/llms/writing-tests.md` has only a link to the file: it is close to the limit of 30 000 characters.
- `DemoMSSQL.Tests.LocalDeployTests` (`LocalOnly`) fails on the local database of the maintainer with a checksum mismatch of `007.migration.sql`, as before this task (`done/0096-09-checksums-line-endings.md`).
- `Tests/root.test.sql` is deleted in the same change. It only showed that a test can be in the root of `Tests/`, and the new test is there.

## Result
- `Tests/code-compiles.test.sql` in DemoMSSQL, and the recipe "All code still compiles (SQL Server)" in `docs/unit-testing/index.md`, which includes the file. `mkdocs.yml` has `check_paths`, so a missing file fails the build; `.github/workflows/docs.yml` runs when the script changes.
- `SchemaChangeDetector` knows `sp_refreshsqlmodule`: a test with it runs alone when the tests run in parallel. The release note of 0099-08-01 names it.
- Decisions: SQL Server only; a test of the project, not a check inside DbLive.
- Tests: one more case in `SchemaChangeDetectorTests`. `DbLive.Tests`, `DemoMSSQL.MSTest.Tests` and `SqlTestsInParallelTests` of `DbLive.MSSQL.Tests` pass, `DemoMSSQL.Tests` but for `LocalDeployTests` (Notes).
