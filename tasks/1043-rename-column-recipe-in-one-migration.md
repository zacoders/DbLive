---
type: docs
priority: medium
created: 2026-12-31
---
# The recipe for renaming a column: one migration instead of two

## Problem
Found while working on 1027.

The recipe in `docs/llms/rename-column.txt` splits the change: migration 002 adds the column and the sync trigger, 003 copies the rows. Decision of the maintainer, 2026-12-31: the docs do not teach to split such a change into several migrations, one is better. `zero-downtime.md`, `table-split.md` and DemoMSSQL do it in one since 1027, so the reference for agents says something else than the pages.

The split has a cost of its own: the trigger is on in the setup of 003, so the test of the copy passes without any copy unless the setup switches the trigger off (the problem of 1027). In one migration the setup runs before the trigger exists.

## Where
`docs/llms/rename-column.txt` §18.5:
- `:7` and `:9`, the steps: "Version v+1 copies the existing rows", the breaking script `<v+1>.breaking.sql`
- `:25-178`, the example for SQL Server, and `:181-182`, the breaking script in the version of the copy and the trigger that is off in the setup
- `:190-222`, the unique index, with its own 002 and 003
- `:224`, the column that moves to another table: "The versions, the tests and the breaking script are as above"
- `:271-427`, the example for PostgreSQL, and `:410-427`, what differs

## Fix
Migration 002 does all of it, with `TransactionWrapLevel: None`. Each step can run twice, and the copy in batches is at its end. The model is `src/Demo/DemoMSSQL/Scripts/Migrations/007.migration.sql`.

**SQL Server** (not run yet)
- The column and its default only if they do not exist, `create or alter trigger`, then the loop as it is.
- The comment "Runs in one transaction, so no write gets between the new column and its trigger" goes. A row that the old application writes between the two has no `FullName`, and the copy takes the rows with `FullName is null`.
- The filtered unique index comes before the trigger, with `if not exists`. Without a transaction it can have `online = on` in the same migration, so the advice at `:218` to give it a version of its own goes (see 1035).

**PostgreSQL**: a file with several statements is one implicit transaction, so the whole migration is one `do` block. Verified on PostgreSQL 13, 18 and 19 with the command `test`, with the setup and the tests of the recipe, 2500 rows and without `disable trigger`: they pass, and without the loop the test of the copy fails.

```sql
do $do$
declare
    ... -- as in 003.copy-full-name.sql
begin
    alter table users add column if not exists full_name varchar(100);

    create or replace function tmp_users_sync_full_name() returns trigger
    language plpgsql
    as $f$ ... $f$;

    drop trigger if exists tmp_users_sync_full_name on users;
    create trigger tmp_users_sync_full_name ...;
    commit; -- releases the lock of alter table before the copy

    loop
        ... -- as in 003.copy-full-name.sql, with a commit after each batch
    end loop;
end $do$;
```

**Both**
- The setup without `disable trigger`. The tests and the breaking script get the number 002.
- To check on PostgreSQL: the two versions after the copy for `check ... not valid` and `validate constraint` (`:415-427`) fit into the `do` block too, each followed by a `commit`.

- [ ] Together with 1029? It changes the trigger of the same example, and both need the whole recipe to run on all four servers. Proposal: yes, 1029 first, in one go.

## Docs to update
- `docs/llms/rename-column.txt` §18.5
- `docs/llms.txt`, if the description of the file changes

## Done when
- [ ] The scripts taken from the text run with the command `test` on SQL Server 2017 and 2025 and on PostgreSQL 13 and 19: the migration tests and the deployment test
- [ ] Without the loop the test of the copy fails on each of them
- [ ] The migration stopped after the first batch runs again and copies the rest
- [ ] The variant with the unique index was run too
- [ ] No split into several migrations is left in §18.5
- [ ] Docs updated

## Notes
- 1035 wants a version of its own for the filtered index of the old column. In a migration without a transaction it does not need one.
