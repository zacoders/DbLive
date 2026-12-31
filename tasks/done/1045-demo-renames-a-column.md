---
type: chore
priority: medium
created: 2026-12-31
closed: 2026-12-31
---
# Demo projects: rename a column without downtime

## Release note
None. Demo projects and docs only.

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
2. The unique index `UX_Users_FullName` with the filter `FullName is not null`, `online = on`.
3. The sync trigger.
4. The copy in batches, `set Name = Name`.

**Breaking script** `008.breaking.sql`: drops the trigger, `IDX_Users_Name`, the default and `Name`. It does not read the whole table. The maintainer, 2026-12-31: a check that reads every row is not acceptable for a huge table, and the migration test covers the copy. The recipe has two more statements that read it, so here (verified, see Notes):
- `with nocheck add constraint ... check ( FullName is not null )` instead of `with check`: new rows are checked, existing ones are not read. The constraint is then not trusted (`is_not_trusted = 1`). It cannot move into the migration: the `after` trigger fills `FullName` after the check, so the inserts of the old application would fail.
- `UX_Users_FullName` keeps its filter instead of the rebuild with `drop_existing`. A foreign key cannot refer to a filtered index.

- [x] Is a constraint that is not trusted good enough for the demo? Suggested: yes, with a comment that `with check` is the choice for a small table. Done as suggested: the maintainer, 2026-12-31, "the main idea of a move without downtime is that there are no long blocking operations", and named the check constraint of the docs, which blocks the table, as a gap.

**Procedure.** `GetUser2` is `select *`, so the new column changes its result. `GetUser.sql` creates `GetUser3` with a list of columns, and `GetUser.breaking.sql` drops `GetUser2` too.

**Tests.** The SQL tests run before and after the breaking phase, so those that use `Users.Name` go over to `FullName`: the two in `Tests/Common` and the three of `GetUser`. `unique-user-name.test.sql` expects `IDX_Users_Name` in the error, which becomes `UX_Users_FullName`.

**Migration tests**: `008.setup.test.sql` with a few rows, also with ids of 0 and below, and 5000 generated users, so that the copy needs several batches, a test of the copy, and tests of the writes of the old and of the new application, with two rows in one insert and a change of case only.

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
- `docs/llms/rename-column.md`: here only the rows of its setups and their tests, the rest in 1043
- `docs/deployment/zero-downtime.md` and `docs/examples/table-split.md`: the rows of the setup of 007
- `docs/llms/writing-tests.md` §8.4, `docs/unit-testing/index.md` and `AGENTS.md`: one problem, one test

## Done when
DemoMSSQL:
- [x] The question above is answered
- [x] The migration tests, the SQL tests and the deployment test pass on SQL Server 2017 and 2025
- [x] Without the copy the test of the copy fails, without the trigger the tests of the sync fail
- [x] The migration stopped after the first batch runs again and copies the rest
- [x] 2 million rows: the time of the breaking script is measured, and its statements read no whole table
- [x] `where FullName = @FullName` uses the filtered index
- [x] Both applications write during the migration and during the breaking script: no lost write, and no row where the columns differ
- [x] Docs updated

Chinook:
- [x] The migration tests, the SQL tests and the deployment test pass on PostgreSQL 13 and 19
- [x] Without the copy the test of the copy fails, without the trigger the tests of the sync fail
- [x] The migration stopped after the first batch runs again and copies the rest
- [x] Docs updated: the row of Chinook

## Notes
- 1043 takes the scripts from here, so the recipe and the demo stay the same.
- 2026-12-31, maintainer: SQL Server first, then Chinook.
- Verified on SQL Server 2017 and 2025 (Developer), 2 million rows, while another session reads and one writes. How long the statement ran, and the longest wait of the two (2017 / 2025):

| Statement | ms | Read waits, ms | Write waits, ms |
| --- | --- | --- | --- |
| `add FullName ... null, constraint ... default newid() for Name` | 79 / 21 | 65 / 12 | 119 / 27 |
| the filtered unique index, offline | 226 / 233 | 21 / 13 | 261 / 243 |
| the same with `online = on` | 293 / 235 | 24 / 21 | 239 / 213 |
| `with check add constraint` | 392 / 501 | 377 / 495 | 386 / 540 |
| `with nocheck add constraint` | 17 / 19 | 17 / 13 | 62 / 63 |
| `with check check constraint` after `with nocheck` | 307 / 469 | 297 / 443 | 304 / 446 |
| the index without the filter, `drop_existing = on` | 1911 / 2728 | 1908 / 2722 | 1926 / 2731 |
| the same with `online = on` | 3940 / 4795 | 23 / 24 | 138 / 124 |
| `alter column ... not null` | 6138 / 6061 | 6132 / 6044 | 6161 / 6083 |
| the same with `online = on` | 7334 / 2965 | 13 / 16 | 1416 / 1023 |

- So nothing makes the constraint trusted without a lock of the whole table: `with check check constraint` holds `Sch-M` while it reads every row, as `with check add constraint` does.
- `online = on` still makes writes wait for about 0.2 s, but this does not grow with the build: 0.2 to 0.3 s on 8 million rows, for a build of 0.3 s and for one of 20 s. The offline build grows with the table, so the migration has `online = on`. The index is built before the copy, while the column is empty: 0.3 s on 8 million rows, 5 s after the copy.
- Verified on both, 2 million rows, the breaking script while the new application writes: each statement takes 1 to 3 ms and 49 to 174 logical reads, of a table with 22 000 pages. `alter table` waits for the open transactions of the application first: 0.36 s once, while the tests of the solution ran on the same machine.
- Verified on both: 2 million rows with 4 writers, 30 000 rows with 8 writers (also with `RECURSIVE_TRIGGERS` and with `READ_COMMITTED_SNAPSHOT` on). The old application writes during the migration, both side by side, the new one during the breaking script. No lost write, no row where the columns differ, no error, no deadlock. The migration takes 49 s and 53 s on 2 million rows (with `delayed_durability = forced`, so without the wait for the disk at each commit), and no lock escalates.
- Verified: the breaking script 408 times on 2017 and 321 times on 2025 against 8 writers of the new application, rolled back each time: no deadlock.
- Verified on both, changes of the migration and the test that fails: no copy, a copy from id 1 → the copy; the default `N'?'` → the new application; a comparison of the values instead of `update(Name)` → the old application; no filter, or a trigger that does nothing → all three.
- The old `GetUser2` is `select *`, so between `Default` and `Breaking` it returns `FullName` too. The old application gets one more column, the last one. `GetUser3` has a list of columns.
- **Maintainer, 2026-12-31:** the setups of the migration tests have a few rows with ids of 0 and below, not 2500 generated from `sys.all_columns`. The same in 007 of DemoMSSQL and in both examples of `docs/llms/rename-column.md`. `007.all-batches-are-copied.test.sql` is gone, `007.phones-moved.test.sql` checks these persons too. So no test finds a loop that ends after its first batch any more.
- Verified with these rows, on SQL Server 2017 and 2025 (DemoMSSQL and the recipe, also its nullable variant) and on PostgreSQL 13 and 19 (the recipe), with the command `test`: the SQL tests and the deployment test pass. Without the copy and with a copy from id 1 the test of the copy fails.
- **Maintainer, 2026-12-31, later:** 008 needs more rows after all, about 5000 generated users, because the copy goes in batches of 1000. The same in 007 and in both examples of `docs/llms/rename-column.md`, so this replaces the decision above. No negative ids in bulk: three explicit rows with ids of 0 and below are enough. The setups do not set the identity back. The generated rows come first, with the ids 1001 to 6000, and the rows that the tests check by value have the ids from 10001, so new rows come right after them and the tests of the writes select with `where UserId > 10000`. In the recipe for PostgreSQL the identity gives the ids, 1 to 5000 and from 5001. The tests of the copy list the rows that have a name of their own and count the generated ones.
- The rows come from `sys.all_columns` (9985 rows in a new database on SQL Server 2017, 12838 on 2025). Not from `sys.columns`: it has 998 and 1269 there, so `top (5000)` gives no more than that. `generate_series` needs SQL Server 2022.
- Verified with these rows, with the command `test`: the SQL tests and the deployment test pass for DemoMSSQL and the recipe, also its variants with a unique index and with a nullable column, on SQL Server 2017 and 2025, and for the recipe on PostgreSQL 13 and 19.
- Verified: the test of the copy fails without the copy, with a loop that ends after its first batch and with a copy from id 1, and the tests of the writes fail when the triggers do nothing: 007, 008 and the recipe on SQL Server 2025, the recipe on PostgreSQL 19.
- **Maintainer, 2026-12-31:** the tests of the writes of each application are split, in 007 and in 008: `...-app-updates-are-synced.test.sql` changes existing rows, `...-app-inserts-are-synced.test.sql` adds new ones. The second one takes the new ids from `output inserted.PersonId into @NewPersons`, also for the expected rows. Verified on SQL Server 2017 and 2025: the tests of the inserts fail when a trigger handles only one row of a statement.
- **Maintainer, 2026-12-31:** tests are not complex: one problem, one test, single responsibility. It is a recommendation, not a rule: such tests are easier to write and to understand. Written down in the docs and in `AGENTS.md`.
- The other SQL tests of the demo projects were read for the same (maintainer, 2026-12-31: split and simplify them). AdventureWorks: the tests of `uPurchaseOrderHeader` and `uSalesOrderHeader` are two and three files, and `iduSalesOrderDetail` compares three result sets instead of one joined row. `uPurchaseOrderDetail` and `uWorkOrder` stay as they were, with the history row of their arrange in the expected rows (the maintainer reverted the `delete` in the arrange: it is clumsy). `uPurchaseOrderDetail.order_with_two_lines` has no such `delete` any more either; with the bug of 1013 back in the trigger it still fails (verified). DemoMSSQL: `007.new-app-updates-are-synced` does not change `LastName` any more, `007.other-columns-change-no-phone` checks it. The tests of the recipe in `docs/llms/rename-column.md` are left to 1043.
- Verified: with the condition on `Status` inverted in both header triggers the old tests of these triggers passed, the four new tests of `RevisionNumber` fail. Without the update of the territory only `subtotal_changes_the_territory` fails. The SQL tests and the deployment test of both projects pass on SQL Server 2017 and 2025.
- Chinook, how it differs from 008 of DemoMSSQL: `employee_id` has no identity, so the tests of the inserts give the ids themselves (from 20001), as the application does, and the rows of the setup have the ids 1001 to 6000 and from 10001. The copy leaves out the rows without a title. The tests of the updates also clear a title and set one for an employee who has none.
- Verified on PostgreSQL 13 and 19 with the command `test`: all 14 SQL tests and the deployment test pass. Changes of the migration and the tests that fail: no copy, a loop that ends after its first batch, a copy from id 1 → the copy; a trigger function that does nothing → the four tests of the writes; one that knows only one application → the two tests of the other; `<>` instead of `is distinct from`, or a comparison without the case → both tests of the updates. Without the settings file the migration fails at its first `commit` (`2D000: invalid transaction termination`).
- Verified on both: an error in the third batch leaves 1999 of 5016 titles copied and the migration not applied. The next deployment copies the rest.
- Verified on both: a row with the id -500 that another transaction commits while `alter table` waits for it is copied.
- Verified on both, 30 000 rows with 8 writers and 2 million rows with 4: the old application writes during the migration, both side by side, the new one during the breaking script. No lost write, no row where the columns differ, no error, no deadlock. On 2 million rows the migration takes 27 s and 30 s, and the longest write waits 0.3 s and 0.2 s. The breaking script takes 19 ms, and the longest write during it 60 ms and 52 ms.

## Result
- DemoMSSQL: migration 008 renames `dbo.Users.Name` to `FullName`, a `not null` column with a unique index: the column, the filtered index built online, the sync trigger and the copy in batches in one migration without a transaction. `008.breaking.sql` changes only the metadata. `GetUser3` replaces `GetUser2`.
- Demo.PostgreSQL.Chinook: migration 20261231120000 renames `employee.title` to `job_title`, a nullable column: one `do` block with the column, the trigger and the copy in batches. Its breaking script drops the trigger, its function and `title`.
- Tests: each migration has a setup with 5000 generated rows and a few that are checked by value, a test of the copy, and tests of the updates and the inserts of the old and of the new application. The same rows and the split of the tests are in 007 of DemoMSSQL.
- The SQL tests of AdventureWorks were split and simplified: one problem, one test, a recommendation that is now in the docs and in `AGENTS.md`.
- The recipe in `docs/llms/rename-column.md` takes the scripts from here in 1043.
