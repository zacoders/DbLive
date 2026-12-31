---
type: docs
priority: low
created: 2026-12-29
---
# Docs: a `not null` column with a default is not always a change without downtime

## Problem
Found by the code review of 2026-12-29 before the release of 3.0.0. The advice was there before this branch.

The docs name "a non-null column with a default" as a change without downtime. In two cases it writes every row, under an exclusive lock of the table until the migration commits:

| Case | Verified |
| --- | --- |
| SQL Server, Standard edition | `alter table dbo.Orders add Source int not null default 0` on 300 000 rows writes 40.9 MB of log on SQL Server 2022 Standard, and 2.3 KB on 2025 Enterprise Developer, which changes only the metadata |
| PostgreSQL, a volatile default | `add column b uuid not null default gen_random_uuid()` gives the table a new file on PostgreSQL 19 (`pg_relation_filenode`), a constant default does not |

On a large table every query of the application waits meanwhile.

## Where
- `docs/llms/migrations.md:200`, §18.4
- `docs/deployment/migrations.md:9`, rule 3
- `docs/deployment/zero-downtime.md:25`, step 1

## Fix
Name the two cases in §18.4 and in step 1, and the way around them for a large table (not run yet):

1. A nullable column with a default that holds for new rows only. SQL Server: `add Source int null constraint DF_Orders_Source default 0`, without `with values`. PostgreSQL: `add column` without a default, then `alter column ... set default`.
2. A version of its own fills the old rows in batches (§18.7).
3. Then a check constraint. SQL Server: `with nocheck`, because `with check` and `not null` read the whole table under a lock. PostgreSQL: `not valid`, because `validate constraint` and `set not null` read the whole table. Both are in `docs/llms/rename-column.md` §18.5 (1043).

Rule 3 of `migrations.md` needs only a link.

## Docs to update
The three files above.

## Done when
- [ ] The way around was run on SQL Server Standard and on PostgreSQL: step 1 writes no rows
- [ ] SQL Server 2025 Standard is checked too
- [ ] Docs updated
