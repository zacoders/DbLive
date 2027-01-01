---
type: chore
priority: low
created: 2027-01-01
---
# Demo DemoMSSQL: one test that all code objects still compile

## Problem
A breaking script can drop a column that a procedure still reads. SQL Server does not complain, and the first call fails in production. Today only a test that calls the object finds it, and only when it reaches the branch with the column.

One SQL test can check every procedure, function, view and trigger of the project at once. It runs none of them, so it needs no parameters.

## Where
`src/Demo/DemoMSSQL/Scripts/Tests/code-compiles.test.sql`

## Fix
The test calls `sp_refreshsqlmodule` for every object in `sys.sql_modules` that is not schema-bound. It collects the errors and fails with the list: the type of the object, its name, the error.

```
SQL_STORED_PROCEDURE [dbo].[Broken_Proc]: Invalid column name 'Name'.
VIEW [dbo].[Broken_View]: Invalid column name 'Name'.
```

It does not replace the tests that call the objects (rule 23 of `docs/llms.txt`), see the limits in Notes.

- [ ] Does the test become a recipe in the docs? Proposal: yes, a copy of the demo file, with its limits.
- [ ] The same for PostgreSQL? Proposal: no. It needs the extension `plpgsql_check`, which the image `postgres:18` does not have.

## Docs to update
- `docs/examples/index.md`, "Worth a look in DemoMSSQL"
- If it becomes a recipe: `docs/unit-testing/index.md` and `docs/llms/writing-tests.md` §8.1

## Done when
- [x] The test finds a missing column in a procedure, a function, a view and a trigger
- [x] The failed test shows the type and the name of every broken object
- [ ] The tests of the demo projects pass
- [ ] The questions above are answered
- [ ] Docs updated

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

- 2027-01-01, decision of the maintainer: no check of `sys.sql_expression_dependencies`. It finds the missing tables, functions and procedures, but gave false positives on a real database. Known ones (verified): `inserted` and `deleted` in a trigger, a method of an `xml` column, `exec` of a procedure without its schema, and a procedure that names a table on purpose, such as `drop table if exists dbo.Legacy`. A condition excludes all but the last one.
- The test ends with `throw`, not with `assert = 'empty'` over a table of errors. A failed `sp_refreshsqlmodule` rolls back the transaction of the test, and then DbLive reports `The transaction of the test ended before the test did: ...` without the list (verified).
- Other ways, verified on the same set of procedures:
  - `set showplan_all on`, then `exec` without parameters: finds missing tables, and a missing column next to a temporary table too. It has to be alone in its batch, and a SQL test is one batch, so it needs a C# test. It calls procedures only, and `select ... into #t` is a false positive.
  - `sys.dm_exec_describe_first_result_set_for_object`: misses a missing table in a branch, and fails on temporary tables.
  - `set fmtonly on`: deprecated, finds nothing when a parameter is not given, and fails on temporary tables.
- PostgreSQL 18 with the package `postgresql-18-plpgsql-check`: the same kind of test passes on Demo.PostgreSQL.Chinook and finds missing tables, columns and functions. A temporary table that the function creates is a false positive.
- `Tests/root.test.sql` is deleted in the same change. It only showed that a test can be in the root of `Tests/`, and the new test is there.
