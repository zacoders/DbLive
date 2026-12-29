---
type: docs
priority: high
created: 2026-12-29
---
# The recipe for renaming a column: a unique index on the new column breaks the running application (SQL Server)

## Problem
Found by the check of the docs against the code of 2026-12-29. Verified on SQL Server 2025 with the migration 002 of the recipe, taken from the text of the file.

### 1. The unique index
`docs/llms/rename-column.txt` says to create the indexes of the old column on the new one too, and names no exception for a unique index. With a plain one, inserts of the old application fail during the release:

```sql
create unique index UX_Users_FullName on dbo.Users ( FullName );

insert dbo.Users ( Name ) values ( N'a' ), ( N'b' );
-- Msg 2601: Cannot insert duplicate key row in object 'dbo.Users' with unique index 'UX_Users_FullName'.
-- The duplicate key value is (<NULL>).
```

The sync trigger is an `after` trigger, so the rows have `FullName = null` when SQL Server checks the index, and a unique index allows one `NULL`. An insert of one row works, so a simple test does not find it.

Before the copy of the rows the index cannot be created at all: Msg 1505, the rows that are there have `NULL` (verified).

The recipe is for a release without downtime, so the error comes in production, while the old application runs.

PostgreSQL is not affected (verified): its `before` trigger fills the column first, and a unique index allows many `NULL`.

### 2. `default newid()` for a short column
The recipe says to use `default newid()` when the old column has a unique index. In a column shorter than 36 characters the insert of the new application fails: `nvarchar(20)` gives Msg 8115, `Arithmetic overflow error converting expression to data type nvarchar.` (verified).

## Where
- `docs/llms/rename-column.txt:173`, "Check constraints, indexes and foreign keys"
- `docs/llms/rename-column.txt:171`, "The temporary default"

## Fix
1. SQL Server: a filtered unique index, `create unique index ... on dbo.Users ( FullName ) where FullName is not null`. The insert of several rows works with it, and it still rejects a duplicate (both verified). Say what it needs: a session with `QUOTED_IDENTIFIER OFF` cannot write to a table with a filtered index (Msg 1934, verified), and a foreign key cannot refer to such an index.
2. For a short column give a default that fits, such as `left(convert(varchar(36), newid()), 20)`, and say that a shorter text is less unique. Not tested yet.

- [ ] Does the breaking script replace the filtered index with a plain one? By then no row has `NULL`. The build of the index locks the table, or needs `online = on` (Enterprise, Azure SQL).
- [ ] The columns that move to another table (the second recipe): is there a unique index on the value itself with the same problem?

## Docs to update
- `docs/llms/rename-column.txt` §18.5
- `docs/deployment/zero-downtime.md`, if it gets the same advice; now it has no unique index on the copied value

## Done when
- [ ] The recipe with a unique `Name` runs on SQL Server 2017 and 2025: the migration tests, and inserts of several rows by the old and by the new application between `Default` and `Breaking`
- [ ] The default for a short column is tested
- [ ] The questions above are answered
- [ ] Docs updated

## Notes
- The four recipes of the file as they are, without a unique index, pass the deployment test on both servers, and a `MERGE` of the old application keeps the columns equal (verified by the check of the docs).
