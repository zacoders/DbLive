---
type: docs
priority: low
created: 2026-12-29
closed: 2027-01-01
---
# Docs: a `not null` column with a default is not always a change without downtime

## Release note
None. Documentation only; DbLive behaves as before.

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
- [x] The way around was run on SQL Server Standard and on PostgreSQL: step 1 writes no rows
- [x] SQL Server 2025 Standard is checked too
- [x] Docs updated

## Notes
- **Maintainer, 2027-01-01:** a short warning with the simple way around, not the full recipe of "Fix": the column stays nullable, to fill the old rows is optional, the check constraint is one sentence with a link.
- Verified on 2027-01-01, plain SQL without DbLive, 3 million rows of about 110 bytes, a session on SQL Server that reads one row again and again. Three servers ran at the same time on one computer, so the seconds can be too high. How long `alter table ... add ... not null default` ran:

| Default | SQL Server 2025 Standard Developer | SQL Server 2025 Enterprise Developer | PostgreSQL 19 |
| --- | --- | --- | --- |
| `0` | 8.9 s | 12 ms | 11 ms |
| `sysutcdatetime()`, `now()` | 4.8 s | 8 ms | 4 ms |
| `newid()`, `gen_random_uuid()` | 7.8 s | 10.3 s | 15.5 s |
| `bigserial` | | | 12.9 s |

- On SQL Server the reader waited as long as each slow statement ran. On PostgreSQL there was no reader; the slow statements gave the table a new file, the fast ones did not.
- So there is a third case that "Problem" does not name: `newid()` writes every row on Enterprise too.
- Verified, the way around: on SQL Server 2025 Standard Developer `add ... int null constraint ... default 0` ran for 4 to 8 ms and wrote 2 KB of log. With `with values` it wrote 215 MB for 1 million rows. On PostgreSQL 19 `add column` and `set default` in one transaction keep the file of the table; `add column token uuid default gen_random_uuid()` in one statement gives it a new one, a nullable column too. On both a new row gets the default and the old ones keep `null`.
- Verified on SQL Server 2025 Standard Developer: the old rows filled in batches of 4000, then the check constraint `with nocheck` in 4 ms.
- Not run: the way around on SQL Server 2022 Standard, Express and Web editions, Azure SQL.

## Result
Docs only:
- `docs/llms/migrations.md` §18.4 and `docs/deployment/zero-downtime.md`, step 1: which defaults write every row, and the nullable column with a default for new rows only.
- `docs/deployment/migrations.md`, rule 3: a link to step 1.
