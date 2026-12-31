---
type: chore
priority: medium
created: 2026-12-31
---
# Demo projects: rename a column without downtime

## Problem
No project of the repository renames a column. The recipe in `docs/llms/rename-column.md` §18.5 exists only as text: its scripts were run for 1029, but no test in CI runs them, so an error in a later edit of the text stays unnoticed. Migration 007 of DemoMSSQL is the nearest example, and it moves a column to another table.

Decision of the maintainer, 2026-12-31: do the rename in the demo projects first, then carry it into the docs. The docs are 1043, after this task.

## Where
- `src/Demo/DemoMSSQL/Scripts/Migrations/`: new version 008. Model: `007.migration.sql`
- `src/Demo/DemoMSSQL/Scripts/Code/dbo/stored-procedures/GetUser.*`
- `src/Demo/DemoMSSQL/Scripts/Tests/Common/admin-must-exists.test.sql`, `unique-user-name.test.sql`
- `src/Demo/Demo.PostgreSQL.Chinook/Scripts/Migrations/`: a new version with a timestamp (`EnforceTimestampVersion`)

## Fix
### DemoMSSQL: `dbo.Users.Name` becomes `FullName`
The column is `not null` and has the unique index `IDX_Users_Name` (migration 005): the hardest variant of the recipe.

**Migration 008**, one migration, `TransactionWrapLevel: None` and `ReadCommitted` (the project has `Serializable`), as 007. Each step can run twice:
1. `FullName nvarchar(128) null`, and the temporary default `newid()` for `Name`: the new application inserts rows without `Name`, and `not null` and `IDX_Users_Name` are checked before the trigger replaces the value.
2. The unique index `UX_Users_FullName` with the filter `FullName is not null`.
3. The sync trigger.
4. The copy in batches, `set Name = Name`.

**Breaking script** `008.breaking.sql`: drops the trigger, `IDX_Users_Name`, the default and `Name`. It does not read the whole table. The maintainer, 2026-12-31: a check that reads every row is not acceptable for a huge table, and the migration test covers the copy. The recipe has two more statements that read it, so here (not run yet):
- `with nocheck add constraint ... check ( FullName is not null )` instead of `with check`: new rows are checked, existing ones are not read. The constraint is then not trusted (`is_not_trusted = 1`). It cannot move into the migration: the `after` trigger fills `FullName` after the check, so the inserts of the old application would fail.
- `UX_Users_FullName` keeps its filter instead of the rebuild with `drop_existing`. A foreign key cannot refer to a filtered index.

- [ ] Is a constraint that is not trusted good enough for the demo? Suggested: yes, with a comment that `with check` is the choice for a small table.

**Procedure.** `GetUser2` is `select *`, so the new column changes its result. `GetUser.sql` creates `GetUser3` with a list of columns, and `GetUser.breaking.sql` drops `GetUser2` too.

**Tests.** The SQL tests run before and after the breaking phase, so those that use `Users.Name` go over to `FullName`: the two in `Tests/Common` and the three of `GetUser`. `unique-user-name.test.sql` expects `IDX_Users_Name` in the error, which becomes `UX_Users_FullName`.

**Migration tests**: `008.setup.test.sql` with more rows than two batches and ids of 0 and below, a test of the copy, and tests of the writes of the old and of the new application, with two rows in one insert and a change of case only.

### Chinook: `employee.title` becomes `job_title`
The column is nullable and has no index, and no code uses it: the simple variant.
- The whole migration is one `do` block with `TransactionWrapLevel: None`: the column, the trigger, `commit`, the copy in batches. The script is in 1043, "Fix". `from_id` gets its value after the first `commit`.
- The breaking script drops the trigger, its function and `title`. No `set not null` and no check: an employee without a title is valid.
- The same migration tests, also with a title that each application clears. The sample data has employees, so the setup uses ids of its own.

### Not in this task
The variants that no demo has, a nullable column on SQL Server and a `not null` one on PostgreSQL, are run for 1043.

## Docs to update
- `docs/examples/index.md`, "Worth a look in DemoMSSQL" and the row of Chinook
- `docs/database-as-service.md`: it names `GetUser2` as the current version of the procedure
- `docs/llms/rename-column.md`: not here, in 1043

## Done when
- [ ] The question above is answered
- [ ] DemoMSSQL: the migration tests, the SQL tests and the deployment test pass on SQL Server 2017 and 2025
- [ ] Chinook: the same on PostgreSQL 13 and 19
- [ ] Without the copy the test of the copy fails, without the trigger the tests of the sync fail, in both projects
- [ ] The migration stopped after the first batch runs again and copies the rest, on both servers
- [ ] SQL Server, 2 million rows: the time of the breaking script is measured, and its statements read no whole table
- [ ] SQL Server: `where FullName = @FullName` uses the filtered index
- [ ] Both applications write during the migration and during the breaking script: no lost write, and no row where the columns differ
- [ ] Docs updated

## Notes
- 1043 takes the scripts from here, so the recipe and the demo stay the same.
