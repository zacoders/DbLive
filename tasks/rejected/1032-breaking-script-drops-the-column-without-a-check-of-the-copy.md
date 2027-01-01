---
type: docs
priority: medium
created: 2026-12-29
rejected: 2026-12-31
---
# The table split: the breaking script drops the old column without a check that every phone was copied

## Rejected
Maintainer, 2026-12-31: rejected. The docs cannot recommend such a check: reading large tables can bring the database down. The tests are there to check the copy (`007.phones-moved.test.sql`, and `008.names-are-copied.test.sql` for a renamed column).

## Problem
Found by the code review of 2026-12-29 before the release of 3.0.0. The drop was there before this branch.

`007.breaking.sql` of `docs/deployment/zero-downtime.md` drops `dbo.Person.PhoneNumber`. A phone that is not in `dbo.PersonPhones` at that moment is lost, without an error.

One way to get there: bulk loads do not fire triggers by default. Verified on SQL Server 2025 with the trigger of DemoMSSQL: `bulk insert dbo.Person from ...` of two persons with a phone gives 2 persons and 0 rows in `dbo.PersonPhones`. `SqlBulkCopy` without `SqlBulkCopyOptions.FireTriggers` and `bcp` without a hint are documented to do the same (not run). No page mentions them. A wrong copy is another way (1027, 1033).

The recipe for renaming a column checked first and failed while `Name` was still there. Since 1043 it does not (see Notes).

## Where
- `docs/deployment/zero-downtime.md:276`
- `docs/deployment/breaking-changes.md:30`
- `src/Demo/DemoMSSQL/Scripts/Migrations/007.breaking.sql:16`
- `docs/llms/rename-column.md` §18.5, "A column that moves to another table": its breaking script is described, not shown

## Fix
Begin the breaking script with a check (not run yet):

```sql
if exists ( select *
            from dbo.Person p
            where p.PhoneNumber is not null
              and not exists ( select *
                               from dbo.PersonPhones pp
                               where pp.PersonId = p.PersonId
                                 and pp.IsPrimary = 1
                                 and pp.PhoneNumber = p.PhoneNumber ) )
    throw 50000, 'dbo.Person has phones that are not in dbo.PersonPhones.', 1;
```

- It fails to compile when the column is gone. The script runs in a transaction, so it does not run again after a success; with `TransactionWrapLevel: None` it can.
- Say what to do when it fails: run the no-op update of the copy again for these persons.
- Name bulk loads next to the triggers: `FireTriggers`, `bulk insert ... with ( fire_triggers )`, or run the copy again after the load.

- [x] Is the check still wanted? No, see "Rejected". It reads both tables in the breaking script. For 1045 the maintainer decided on 2026-12-31 that a check that reads every row is not acceptable for a huge table, and that the migration test covers the copy. What is left without it: the docs name bulk loads.

## Docs to update
The three files above under `docs/`.

## Done when
- [ ] The check is in DemoMSSQL and on the pages, and was run with a missing phone and without one
- [ ] The breaking script still runs while the new application writes phones, without more deadlocks than now (1019 has the measurement)
- [ ] Docs name bulk loads

## Notes
- 1028 changes the same script on `breaking-changes.md`.
- 1043 (2026-12-31): `rename-column.md` adds its check constraint `with nocheck`, which does not read the existing rows, and names bulk loads. For a column that moves to another table it has no scripts any more, only the addresses of those of 007 in DemoMSSQL.
