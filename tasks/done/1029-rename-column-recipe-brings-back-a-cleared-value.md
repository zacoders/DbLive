---
type: docs
priority: high
created: 2026-12-29
closed: 2026-12-31
---
# The recipe for renaming a column: on a nullable column a cleared value comes back (SQL Server)

## Release note
None. Docs only.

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
- [x] The recipe runs on SQL Server 2017 and 2025 with a `not null` and with a nullable column: the migration tests, and both applications side by side, also with an update to `null`
- [x] The text says what changes for a nullable column
- [x] The PostgreSQL recipe is checked for the same points (the default, `set not null`)

## Notes
- 2026-12-31, maintainer: 1029 first, then 1043, which puts the same recipe into one migration.
- Verified on 2026-12-31 with the command `test` of DbLive of this branch, with the scripts taken from the text of `rename-column.txt`, on SQL Server 2017 and 2025 and on PostgreSQL 13 and 19:

| Project | Migration tests | Deployment test |
| --- | --- | --- |
| `Name not null`; on SQL Server also with a unique index | pass | passes |
| `Name null`; on SQL Server also with a unique index | pass | passes |
| `Name null` with the old trigger, SQL Server | the test of the sync fails | passes |
| `Name null` with `select 1;` instead of the copy | the test of the copy fails | passes |

- Verified on the same servers: a release over 50 000 rows, the old application writes during `Default`, both side by side after it, the new one during `Breaking`. A quarter of the writes are updates to `null`. No row where the columns differ, no lost write, no cleared value that came back, no deadlock. With `Name not null` every update to `null` fails and changes nothing: Msg 515 on SQL Server, `23502` on PostgreSQL. The unique index variants ran on SQL Server only.
- Verified on SQL Server 2017 and 2025, a nullable `Name`: with `TMP_DF_Users_Name` a row inserted with `FullName = null` gets `?` in both columns. With a plain `UX_Users_Name` an insert of two rows by the new application fails with Msg 2601, with the filter it works.
- Verified: the check in the breaking script fails on a row that the copy left out, and the old column is still there (SQL Server and PostgreSQL). Four writers of the new application during the breaking script, 15 runs on each SQL Server, with and without the unique index: no deadlock.
- PostgreSQL had no bug: the trigger tells an insert from an update by `tg_op`, and there is no temporary default. Only `set not null` does not fit a nullable column.

## Result
Docs only, no change in DbLive. `docs/llms/rename-column.txt` §18.5:
- The trigger for SQL Server takes `FullName is null` for an insert of the old application only when `deleted` has no rows. An update to `null` clears both columns, or fails with Msg 515 while `Name` is `not null`.
- New: what changes for a nullable column on SQL Server (no temporary default, no check in the breaking script, the test, the unique index) and on PostgreSQL (no `set not null`).
- 2026-12-31, maintainer: the check `Name is not null and FullName is null` is out of the breaking script again. It reads the whole table, which is too much for a huge one, and the test of the copy covers it.
