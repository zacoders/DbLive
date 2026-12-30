---
type: docs
priority: high
created: 2026-12-29
---
# The recipe for renaming a column: on a nullable column a cleared value comes back (SQL Server)

## Problem
Found by the code review of 2026-12-29 before the release of 3.0.0. Verified on SQL Server 2025 with the trigger of the recipe and `Name nvarchar(100) null`:

```sql
insert into dbo.Users ( FullName ) values ( N'Ann' );
update dbo.Users set FullName = null where UserId = 1;
-- Name = 'Ann', FullName = 'Ann'
```

The trigger takes every row with `FullName is null` for an insert of the old application, also one from an `update`, and writes the old `Name` back. The new application gets no error and believes that the value is cleared. The old text stays after the breaking phase too.

The table of the example has `Name ... not null`, but nothing says that the recipe is only for such a column. The PostgreSQL trigger tells an insert from an update (`tg_op`), and the recipe for two tables handles `null`.

## Where
`docs/llms/rename-column.txt:55-69`, the trigger `TMP_Users_SyncFullName`, and the explanation at `:180`

## Fix
`FullName is null` means the old application only in an insert:

```sql
        where i.FullName is not null or exists ( select * from deleted );
        ...
        where i.FullName is null and not exists ( select * from deleted );
```

Verified on a nullable column: the new application clears `FullName`, the old one clears and changes `Name`, inserts of two rows by both. The columns are equal each time.

With `Name ... not null`, an update to `null` should then fail with Msg 515 instead of being taken back without a word (not run).

For a nullable column the recipe also has to say:
- no temporary default, `TMP_DF_Users_Name`: `Name` needs none, and with it an insert with `FullName = null` gets `?` (not run);
- no `check ( FullName is not null )` in the breaking script. Without it nothing checks that the copy left nothing out, so another check is needed, such as a count of the rows with `Name is not null and FullName is null`.

## Docs to update
- `docs/llms/rename-column.txt` §18.5

## Done when
- [ ] The recipe runs on SQL Server 2017 and 2025 with a `not null` and with a nullable column: the migration tests, and both applications side by side, also with an update to `null`
- [ ] The text says what changes for a nullable column
- [ ] The PostgreSQL recipe is checked for the same points (the default, `set not null`)
