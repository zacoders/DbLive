---
type: docs
priority: medium
created: 2026-12-31
---
# The recipe for renaming a column: one migration instead of two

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
- `docs/llms.txt`, if the description of the file changes

## Done when
- [ ] The scripts taken from the text run with the command `test` on SQL Server 2017 and 2025 and on PostgreSQL 13 and 19: the migration tests and the deployment test
- [ ] Without the loop the test of the copy fails on each of them
- [ ] The migration stopped after the first batch runs again and copies the rest
- [ ] The variants with the unique index and with a nullable column were run too
- [ ] PostgreSQL: a row with a smaller id that another transaction commits while `alter table` waits is copied
- [ ] No statement of §18.5 for SQL Server reads the whole table under a lock, but those named for a small table
- [ ] §18.5 does not split the column, the trigger and the copy into several migrations. Only an index of a large table has a version of its own
- [ ] The tests of the writes are split in both examples
- [ ] Docs updated

## Notes
- 1035 wants a version of its own for the filtered index of the old column. In a migration without a transaction it does not need one.
- Verified on PostgreSQL 18, 2026-12-31, with the `do` block of "Fix": another transaction inserts a row with id 1 and commits while `alter table` waits. With `from_id` set in `declare` the row has no `full_name` after the migration, on an empty table and on one with 2500 rows from id 10; set after the first `commit`, every row is copied.
