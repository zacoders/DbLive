---
type: docs
priority: medium
created: 2026-12-31
closed: 2026-12-31
---
# The recipe for renaming a column: one migration instead of two

## Release note
None. Docs only.

## Problem
Found while working on 1027.

The recipe in `docs/llms/rename-column.md` splits the change: migration 002 adds the column and the sync trigger, 003 copies the rows. Decision of the maintainer, 2026-12-31: the docs do not teach to split such a change into several migrations, one is better. `zero-downtime.md`, `table-split.md` and DemoMSSQL do it in one since 1027, so the reference for agents says something else than the pages.

The split has a cost of its own: the trigger is on in the setup of 003, so the test of the copy passes without any copy unless the setup switches the trigger off (the problem of 1027). In one migration the setup runs before the trigger exists.

## Where
`docs/llms/rename-column.md` §18.5:
- `:7` and `:9`, the steps: "Version v+1 copies the existing rows", the breaking script `<v+1>.breaking.sql`
- `:14-180`, the example for SQL Server, and `:183-184`, the breaking script in the version of the copy and the trigger that is off in the setup
- `:192-224`, the unique index, with its own 002 and 003
- `:226-242`, the nullable column (new since 1029): `003.breaking.sql`, and the filter of `UX_Users_Name` "in migration 2, before the trigger"
- `:244`, the column that moves to another table: "The versions, the tests and the breaking script are as above"
- `:291-458`, the example for PostgreSQL, and `:430-458`, what differs

## Fix
After 1045: the rename is done in the demo projects first, and the recipe takes the scripts from there (maintainer, 2026-12-31).

Migration 002 does all of it, with `TransactionWrapLevel: None`. Each step can run twice, and the copy in batches is at its end. The model is `src/Demo/DemoMSSQL/Scripts/Migrations/007.migration.sql`.

**SQL Server** (not run yet)
- The column and its default only if they do not exist, `create or alter trigger`, then the loop as it is.
- The comment "Runs in one transaction, so no write gets between the new column and its trigger" goes. A row that the old application writes between the two has no `FullName`, and the copy takes the rows with `FullName is null`.
- The filtered unique index comes before the trigger, with `if not exists`. Without a transaction it can have `online = on` in the same migration, so the advice at `:220` to give it a version of its own goes (see 1035).

**SQL Server, statements that block the table** (verified in 1045 on 2 million rows, SQL Server 2017 and 2025; the maintainer, 2026-12-31: a move without downtime has no long blocking operation, and the check constraint of the recipe is a gap). The scripts of 008 in DemoMSSQL have none of them:
- `:177` and `:222`, `with check add constraint`: reads and writes wait while it reads every row, 0.4 to 0.5 s here, longer on a larger table. `with nocheck` takes 20 ms. `with check check constraint` later is no way out, it locks the table in the same way.
- `:217`, the index built again without its filter: reads and writes wait 1.9 to 2.7 s. Keep the filter. The advice at `:233`, `online = on` or downtime, goes with it, and so does "add the foreign key after the plain one" at `:237`: a table that needs the foreign key needs this build, with `online = on`.
- `:193`, `alter column ... not null`: reads and writes wait 6 s. With `online = on` the writes still wait 1 to 1.4 s. Only for a small table.
- `:176`, "First the check: it fails while a row has no `FullName`": with `nocheck` it does not. The test of the copy covers it.

**PostgreSQL**: a file with several statements is one implicit transaction, so the whole migration is one `do` block. Verified on PostgreSQL 13, 18 and 19 with the command `test`, with the setup and the tests of the recipe, 2500 rows and without `disable trigger`: they pass, and without the loop the test of the copy fails.

```sql
do $do$
declare
    batch_size int := 1000;
    from_id int; -- not set here: declare runs before alter table
    to_id int;
    n int;
begin
    alter table users add column if not exists full_name varchar(100);

    create or replace function tmp_users_sync_full_name() returns trigger
    language plpgsql
    as $f$ ... $f$;

    drop trigger if exists tmp_users_sync_full_name on users;
    create trigger tmp_users_sync_full_name ...;
    commit; -- releases the lock of alter table before the copy

    from_id := (select min(user_id) from users);
    loop
        ... -- as in 003.copy-full-name.sql, with a commit after each batch
    end loop;
end $do$;
```

The full script for a nullable column is `20261231120000.employee-job-title.sql` of Demo.PostgreSQL.Chinook, with its breaking script and tests (1045). Its copy also has `and title is not null`: without it every run updates the rows without a value again.

`from_id` gets its value after the first `commit`, not in `declare` as in 003. `declare` runs before `alter table` waits for the open transactions, so a row with a smaller id that one of them commits meanwhile is not copied, and the migration succeeds. See Notes.

**A column that moves to another table** (`:244`): its script has a plain `create table`, `create unique index` and `create trigger`. Without a transaction they need `if object_id(...) is null`, `if not exists` and `create or alter`, as in 007 of DemoMSSQL.

**Both**
- The setup without `disable trigger`. The tests and the breaking script get the number 002.
- `003.old-and-new-app-are-synced.test.sql` of both examples has the old and the new application, updates and inserts in one test. Split it as in 008 of DemoMSSQL, into `...-app-updates-are-synced` and `...-app-inserts-are-synced` (maintainer, 2026-12-31: here, not in 1045). The file has 28 of the 30 thousand characters that `llms-docs.cs` allows, so the text needs to get shorter elsewhere.
- To check on PostgreSQL: the two versions after the copy for `check ... not valid` and `validate constraint` (`:446-458`) fit into the `do` block too, each followed by a `commit`. `add constraint` has no `if not exists`: `drop constraint if exists` before it, so that the step can run twice.
- An index of a large table keeps a version of its own on PostgreSQL: `create index concurrently` cannot run in a `do` block. That is not a split of the change; `zero-downtime.md:199` says the same.

- [x] Together with 1029? It changes the trigger of the same example, and both need the whole recipe to run on all four servers. Yes, 1029 first (maintainer, 2026-12-31). 1029 is done.

## Docs to update
- `docs/llms/rename-column.md` §18.5
- `docs/llms.txt`, the description of the file
- `docs/llms/migrations.md` §18.7 and `docs/deployment/migrations.md`, "Long-running migrations": both give a copy in batches a version of its own
- `Development.md`, "Documentation": the scripts of the recipe are copies, and how to update them

## Done when
- [x] The scripts taken from the text run with the command `test` on SQL Server 2017 and 2025 and on PostgreSQL 13 and 19: the migration tests and the deployment test
- [x] Without the loop the test of the copy fails on each of them
- [x] The migration stopped after the first batch runs again and copies the rest
- [x] The variants with the unique index and with a nullable column were run too
- [x] PostgreSQL: a row with a smaller id that another transaction commits while `alter table` waits is copied
- [x] No statement of §18.5 for SQL Server reads the whole table under a lock, but those named for a small table
- [x] §18.5 does not split the column, the trigger and the copy into several migrations. Only an index of a large table has a version of its own
- [x] The tests of the writes are split in both examples
- [x] CI fails when a script of the recipe differs from the one of the demo project
- [x] Docs updated

## Notes
- **Maintainer, 2026-12-31:** the demo projects have it right already, so the docs only repeat them, and the recipe has a place where it is tested. So the examples are not the ones of "Fix": the main one for SQL Server is 008 of DemoMSSQL, with its unique index, and the one for PostgreSQL is the nullable column of Chinook. The scripts are copied as they are. A column without a unique index, a nullable one on SQL Server and a `not null` one on PostgreSQL are described as changes of these.
- 1035 wants a version of its own for the filtered index of the old column. In a migration without a transaction it does not need one.
- Verified on PostgreSQL 18, 2026-12-31, with the `do` block of "Fix": another transaction inserts a row with id 1 and commits while `alter table` waits. With `from_id` set in `declare` the row has no `full_name` after the migration, on an empty table and on one with 2500 rows from id 10; set after the first `commit`, every row is copied.
- The recipe had a simplified copy of 007 for a column that moves to another table. It is gone: the text has the addresses of the scripts of 007.
- Verified with the scripts taken from the text, with the command `test`, on SQL Server 2017 and 2025 and on PostgreSQL 13 and 19: the SQL tests and the deployment test pass, for the examples and for these variants: no unique index and the default `N'?'`, a nullable column with a unique index, a foreign key to `FullName` (SQL Server); a `not null` column, also with an index built `concurrently` in a version of its own (PostgreSQL).
- Verified on the same servers: without the copy the test of the copy fails, in the examples and in the variants without a unique index and with a nullable column.
- Verified on the same servers, the examples and the variants without a foreign key and without an own index: an error after the first batch leaves 1000 rows copied, the next deployment copies the rest, and the breaking phase succeeds.
- Verified in 1045 with the same script, not run again here: on PostgreSQL 13 and 19 a row with a smaller id that another transaction commits while `alter table` waits is copied.
- Verified on PostgreSQL 13 and 19: with the check constraint before the copy, an update of another column of a row that is not copied yet fails (23514), so it comes after the copy. `validate constraint` holds `ShareUpdateExclusiveLock`, and a read and a write go on meanwhile. `set not null` after it takes 4 to 6 ms on 3 million rows.
- Verified on SQL Server 2025, a nullable column: when the unique index of `Name` gets no filter, the test of the inserts of the new application fails.
- Verified on SQL Server 2017 and 2025, 6 million rows, one session reads and one writes. How long the statement ran, and the longest wait of the two, ms (2017 / 2025, the two runs):

| Statement | Ran | Read waits | Write waits |
| --- | --- | --- | --- |
| the filter for the index of the old column, `drop_existing = on, online = on` | 6100, 2926 / 4913, 3174 | 514, 33 / 34, 37 | 884, 311 / 578, 261 |
| the same without `online = on` | 771, 619 / 649, 586 | 767, 619 / 649, 590 | 775, 623 / 650, 607 |
| the breaking script that begins with the index without its filter, `online = on`, in one transaction | 4653 / 5204 | 16 / 37 | 194 / 574 |

- So without `online = on` reads and writes wait for the whole build. This build is short because it reads the old index, which is sorted already.

- **Maintainer, 2026-12-31:** the `not null` variant for PostgreSQL has no `validate constraint`, because no demo has it and it reads the whole table. It does as 008 of DemoMSSQL: the breaking script adds the check constraint `not valid`, and the migration is the same as for a nullable column. The column stays nullable in the metadata.
- Verified on PostgreSQL 13 and 19 with the block taken from the text: the SQL tests and the deployment test pass, also with an index built `concurrently` in a version of its own. Without the copy only the test of the copy fails: neither the migration nor the breaking script notices it.
- Verified on both, 3 million rows: `add constraint ... not valid` takes 1 to 5 ms and succeeds with a row without a title, and an insert without a title fails after it. `validate constraint` takes 0.2 s, `set not null` 0.1 to 0.2 s. Once the statement waited 1 s for an autovacuum of the table, which PostgreSQL then cancels (`deadlock_timeout`): so does every `alter table`.

## Result
- `docs/llms/rename-column.md` §18.5: one migration for the column, the trigger and the copy. The scripts are those of 008 of DemoMSSQL and of 20261231120000 of Demo.PostgreSQL.Chinook, without a change but tabs, which are spaces. No statement reads the whole table under a lock. The variants are described as changes of these scripts. New: bulk loads do not fire the trigger, and the check constraint on PostgreSQL is `not valid`, in the breaking script, instead of two more versions with `validate constraint`.
- Of the five tests of an example the text has the copy and two of the writes on SQL Server; the others are named, and those of PostgreSQL have their addresses, so that the file stays below 30 000 characters (it has 29 100).
- `docs/llms/migrations.md` §18.7 and `docs/deployment/migrations.md`: the copy of a renamed or moved column is not a version of its own.
- `.github/scripts/llms-docs.cs` compares the scripts of the recipe with those of the demo projects, and copies them with `-- --fix` (maintainer, 2026-12-31: add it if it is simple). The workflow of the docs also runs when only a migration of a demo project changes. `Development.md` says so.
- 1032, 1034, 1035 and 1036 name the recipe: their text follows it.
