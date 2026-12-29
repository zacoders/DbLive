---
type: docs
priority: high
created: 2026-12-29
closed: 2026-12-29
---
# The recipe for renaming a column: a unique index on the new column breaks the running application (SQL Server)

## Release note
None. The recipe and the second trigger of the table split are new in this release (1005, 1007).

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

The sync trigger is an `after` trigger, so the rows have `FullName = null` when SQL Server checks the index, and a unique index allows one `NULL`. An insert of one row works, so a simple test does not find it. It waits for every other open transaction that inserted a row (verified).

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
2. For a short column give a default that fits, such as `left(convert(varchar(36), newid()), 20)`, and say that a shorter text is less unique. For a number, where `newid()` cannot be a default at all (Msg 206), a sequence with negative values. Both verified.
3. The breaking script replaces the filtered index with a plain one.
4. The test of the recipe inserts two rows of the old application in one statement.

- [x] Does the breaking script replace the filtered index with a plain one? By then no row has `NULL`. The build of the index locks the table, or needs `online = on` (Enterprise, Azure SQL). **Maintainer, 2026-12-29:** yes, filtered in the migration, plain in the breaking script. It is not really a breaking change, but nothing forbids using DbLive this way. For a large table the advice is `online = on` or downtime.
- [x] The columns that move to another table (the second recipe): is there a unique index on the value itself with the same problem? Not on the new table: the trigger inserts whole rows. The old column has the reverse one: the new application inserts a person first and the phone next, and a plain unique index on `Person.PhoneNumber` allows one person without a phone (Msg 2601, verified). It needs a filter from the migration of the triggers on.

## Docs to update
- `docs/llms/rename-column.txt` §18.5
- `docs/deployment/zero-downtime.md`: a unique index on the old column, the order of the drops in the breaking script

## Done when
- [x] The recipe with a unique `Name` runs on SQL Server 2017 and 2025: the migration tests, and inserts of several rows by the old and by the new application between `Default` and `Breaking`
- [x] The default for a short column is tested
- [x] The questions above are answered
- [x] Docs updated

## Notes
- The four recipes of the file as they are, without a unique index, pass the deployment test on both servers, and a `MERGE` of the old application keeps the columns equal (verified by the check of the docs).
- 2026-12-29, maintainer: test the recipe in DemoMSSQL and correct it there. Migration 007 is the second recipe, a column that moves to another table. Its index `UX_PersonPhones_Primary` stays filtered for good (`where IsPrimary = 1`): a person has several phones.
- Verified on 2026-12-29 with DbLive of this branch, with the scripts taken from the text of `rename-column.txt`, on SQL Server 2017 and 2025: the migration tests, the deployment test, and a release over 100 000 rows with three writers of the old application during `Default`, both applications side by side, three writers of the new one during `Breaking`. With a unique index, a unique constraint, a plain index and no index on `Name`: no error, no row where the columns differ, no lost row. With the old advice, a plain unique index after the copy: 50 to 99 inserts per release fail with Msg 2601. The test with two rows finds it, the one with one row did not.
- **Found by the release under load: the copy deadlocks with the application** when the old column has an index, unique or not (Msg 1205, 13 to 38 updates per release; the new index has no part in it). `set FullName = Name` makes the trigger write `Name` and its index again. With `set Name = Name` the trigger writes only `FullName`: no deadlock, and the copy is about twice as fast. `rowlock` on the copy alone does not help, on the copy and in the trigger it does.
- **Found in DemoMSSQL: `007.breaking.sql` deadlocks with the new application**, in 11 of 12 releases under load. It dropped the trigger of `dbo.Person` first, and a write of a phone locks `dbo.PersonPhones`, then `dbo.Person`. With the drops in the other order 2 of 16: `drop trigger` itself against the compilation of a statement of the application. Without a transaction (`TransactionWrapLevel: None`) 0 of 16, too close to 2 of 16 to give up the transaction for it.
- The breaking script on 2 million rows, the longest wait of a read or write of the application: 1.1 to 1.3 s, with `online = on` 0.3 s. The online build works inside the transaction of the script, as its first statement.
- A filtered index serves `=`, `like` and joins, and `order by` once the check `FullName is not null` is there (verified by the plans). So the plain index is needed for a foreign key and for sessions with `QUOTED_IDENTIFIER OFF`, not for the queries.
- Dead end: an `instead of insert` trigger, which fills the column before the index is checked. `scope_identity()` returns null to the application (verified).
- PostgreSQL 18: a plain unique index before the copy, inserts of two rows by both applications, the copy and the breaking script work (verified with `psql`).
- Found on the way: 1022.

## Result
Docs and DemoMSSQL, no change in DbLive.
- `docs/llms/rename-column.txt`: a part for a unique index on the old column on SQL Server, with a filtered index in migration 2 and the plain one in `003.breaking.sql`, `online = on` or downtime for a large table, defaults for a short text and for a number, `QUOTED_IDENTIFIER`, foreign keys. The copy sets the old column. The test inserts two rows of the old application. The second recipe: a unique index on the old column, the order of the drops. PostgreSQL: a plain unique index is right.
- `docs/deployment/zero-downtime.md`: the same two points of the second recipe.
- DemoMSSQL: `007.breaking.sql` drops the trigger of the new table first. The two tests of the sync write several rows in one statement.
