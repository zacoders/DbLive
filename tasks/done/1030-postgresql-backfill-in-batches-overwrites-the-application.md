---
type: docs
priority: medium
created: 2026-12-29
closed: 2026-12-31
---
# Docs: the PostgreSQL backfill in batches overwrites what the application writes meanwhile

## Release note
None. Docs only.

## Problem
Found by the code review of 2026-12-29 before the release of 3.0.0. The example was there before this branch.

```sql
update users set active = true
where user_id in (select user_id from users where active is null limit 10000);
```

When the application holds the lock of a row, the statement waits for it. After the commit PostgreSQL checks only the outer condition again, with the new version of the row. `user_id in (...)` is still true, so a row that is no longer `null` is set to `true`.

Verified on PostgreSQL 19: a session runs `update users set active = false where user_id = 1` and commits while the batch waits. User 1 ends with `active = true`. The change of the application is lost without an error.

The page recommends this for a table that the application uses at the same time.

## Where
- `docs/llms/migrations.txt:222`
- `docs/project/configuration.md:164`

## Fix
Go through the key in ranges:

```sql
update users set active = true
where user_id between from_id and to_id
  and active is null;
```

The condition is on the updated table itself, so PostgreSQL checks it again after the wait. The loop ends when a batch reads fewer rows than `batch_size`, not when it changes no row.

## Docs to update
- `docs/llms/migrations.txt` §18.7
- `docs/project/configuration.md` ("Item settings")

## Done when
- [x] Both places go through the key in ranges, and say why the condition is not in a subquery
- [x] The example was run with a write of another session during a batch

## Notes
- **Maintainer, 2026-12-31:** ranges of the key.
- **Maintainer, 2026-12-31:** a simpler loop than in `docs/llms/rename-column.txt`: `batch_size` in a variable, one query for each batch, the end by the number of rows read. The next batch starts from the last row of the one before, which is done already. The exit has to come after the `update`, and the range has to include `to_id`: with the exit before it and `user_id < to_id`, 5 002 of 25 000 rows stay `null` (verified).
- The first plan was to repeat the condition outside: `where active is null and user_id in (select ... limit 10000)`, with the question whether `exit when n = 0` ends the loop too early. It does.
- Verified on 2026-12-31 on PostgreSQL 19: 20 rows, batches of 5, another session changes the rows of the first batch and commits while the batch waits. Then 1 000 000 rows with batches of 10 000 and no other session, one run each:

| Variant | The change of the application | Rows left `null` | 1 000 000 rows |
| --- | --- | --- | --- |
| The old example | lost, all 5 rows | 0 | not measured |
| Condition twice, `exit when n = 0` | kept | 15, the first batch changed no row | 18.6 s |
| Condition twice, `exit when not exists (...)` | kept | 0 | 17.8 s |
| `for update` in the subquery, `exit when n = 0` | kept | 0 | 20.9 s |
| `for update skip locked` in the subquery, `exit when n = 0` | kept | 0, but 5 when the other session rolls back after the loop | not measured |
| Ranges of the key | kept | 0 | 5.0 s, 5.1 s with the simpler loop |

- The variants with a subquery search the table from the start for every batch.
- No variant fills a row that the application inserts with `null` after the loop. Both pages say so now.

## Result
Docs only. The example in `docs/llms/migrations.txt` §18.7 and in `docs/project/configuration.md` ("Item settings") goes through the key in ranges, and the text says why.

Both examples were taken from the pages as they are and run with `psql`, without DbLive, on PostgreSQL 13 and 19, with batches of 10 000. 25 000 rows with ids from -5: another session changes one row, the whole first batch or the last batch while the loop waits; ids with gaps and rows partly done. Also exactly two full batches, the smallest and the largest `int` as ids, an empty table, and a second run of each. No change of the other session was lost, and no row stayed `null`. No tests in the repository: nothing that runs has changed.
