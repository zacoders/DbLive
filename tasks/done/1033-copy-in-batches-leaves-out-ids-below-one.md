---
type: docs
priority: low
created: 2026-12-29
closed: 2026-12-31
---
# Docs: the copy in batches leaves out rows with an id of 0 or less

## Release note
None. Docs only.

## Problem
Found by the code review of 2026-12-29 before the release of 3.0.0. The loop was there before this branch.

`008.migration.sql` of `docs/deployment/zero-downtime.md` starts with `declare @PersonId int = 0` and reads `PersonId > @PersonId`. Verified on SQL Server 2025 with the loop of the page and persons with the ids -1, 0 and 1, all with a phone: only person 1 gets a row in `dbo.PersonPhones`. The migration succeeds, and `008.breaking.sql` then drops the phones of the other two.

Such ids are real: an identity that starts at the smallest `int` to have twice the range, or a system row with the id 0 or -1.

## Where
`docs/deployment/zero-downtime.md:147`

## Fix
Start from the smallest id, as `docs/llms/rename-column.txt:87` does: `min(PersonId)`, then `PersonId >= @FromId`.

## Docs to update
- `docs/deployment/zero-downtime.md`, step 1
- `docs/llms/rename-column.txt` §18.5, both examples: the same loop, without the extra query

## Done when
- [x] The loop of the page copies persons with the ids -1, 0 and 1, more rows than one batch, and an empty table
- [x] Docs updated

## Notes
- The check of 1032 would find such a loss before the drop.
- **Maintainer, 2026-12-31:** start from `min(PersonId)`.
- **Maintainer, 2026-12-31:** no extra query for the first id of the next batch, as `docs/llms/rename-column.txt` had it: the next batch starts with `set @FromId = @ToId`. So the loop is the one of 1030: one query for each batch, the end by the number of rows read, and the last person of a batch is copied again in the next one.
- **Maintainer, 2026-12-31:** the size of a batch is in a variable, `@BatchSize`, as in 1030. With `top ( @BatchSize )` both statements of a batch still read 5 pages.
- **Maintainer, 2026-12-31:** a comment at `@BatchSize` says to keep it small, without a number: when the locks escalate to the whole table depends on the indexes.
- Verified on SQL Server 2025, one `update` in batches of 1000, 2000 and so on, the largest that still locks rows and not the table: 6000 rows for a no-op update without an index on the column, 5000 with three indexes, and 2000 (14 000 key locks) when the update changes the value and the three indexes with it.
- Not `@PersonId int = -2147483648` with `PersonId > @PersonId`: it leaves out the first row of an identity that starts at the smallest `int` (verified, 2 of 3 rows copied).
- Not `@PersonId bigint`, the smallest id minus 1, with `PersonId > @PersonId`: it copies every row, but the `update` seeks only by the upper end of the range and reads the table from the start in every batch. Verified on 200 000 rows, a batch from the id 50 000: 320 logical reads, 5 with `int`.
- Verified on 2026-12-31 on SQL Server 2025 (LocalDB). `007.migration.sql`, the loop and `008.breaking.sql` were taken from the page as they are and run with `sqlcmd`, without DbLive, on the `dbo.Person` of DemoMSSQL. Phones lost after the breaking script:

| Persons | With a phone | Old loop | New loop | Batches of the new loop |
| --- | --- | --- | --- | --- |
| ids -1, 0 and 1 | 3 | 2 | 0 | 3 |
| 2500 from -1199, every tenth without a phone | 2250 | 1080 | 0 | 1000, 1000, 502 |
| 2500 from -1249000, in steps of 1000 | 2500 | 1250 | 0 | 1000, 1000, 502 |
| 1000 from 1, one full batch | 1000 | 0 | 0 | 1000, 1 |
| 2000 from 1, two full batches | 2000 | 0 | 0 | 1000, 1000, 2 |
| the two smallest `int` and the largest | 3 | 2 | 0 | 3 |
| none | 0 | 0 | 0 | 0 |

- A second run of the new loop, after the phones of the upper half were deleted from `dbo.PersonPhones` with its trigger off, copied them again. It changed no phone in `dbo.Person` and kept a second, not primary phone.
- **Maintainer, 2026-12-31:** the same loop in `docs/llms/rename-column.txt`, for SQL Server and PostgreSQL. It lost no rows before, but had one more query for each batch.
- Verified on 2026-12-31 on SQL Server 2017 and 2025 and PostgreSQL 13 and 19, with the scripts taken from the text of `rename-column.txt`: the migration tests and the deployment test with the command `test` of DbLive of this branch, then the copy, a second run after half of it was undone, and the breaking script with `sqlcmd` and `psql`, on the ids of the table above. Every row has its name in the new column. The last user of a batch is read again in the next one but not updated again: the `update` takes only rows without a `FullName`.

## Result
Docs only. The loop of `008.migration.sql` in `docs/deployment/zero-downtime.md` starts from the smallest id, reads `PersonId >= @FromId` and ends after a batch of fewer than `@BatchSize` persons, as the loop of 1030 does. A comment says why it does not start from 0. Both loops of `docs/llms/rename-column.txt` §18.5 have the same form now. The loops of 1030 have it already, and DemoMSSQL copies with one `update`. No tests in the repository: nothing that runs has changed.
