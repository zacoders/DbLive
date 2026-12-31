---
type: docs
priority: medium
created: 2026-12-29
closed: 2027-01-01
---
# The table split: the phones of a person that the old application deletes stay

## Release note
**Docs: the table split on the page "Zero-Downtime Deployment" left the phones of deleted persons in the database.** When the old application deleted a person, the phones stayed in `dbo.PersonPhones`, without an error. The page now has a foreign key with `on delete cascade`. DbLive itself did not change.

If you copied the example from there or from DemoMSSQL, add the key in a new migration, then delete the phones that have no person:

```sql
alter table dbo.PersonPhones with nocheck
add constraint FK_PersonPhones_Person
    foreign key ( PersonId ) references dbo.Person ( PersonId ) on delete cascade
```

With `with check` the statement fails with Msg 547 while such phones are there.

More: https://zacoders.github.io/DbLive/deployment/zero-downtime/#step-1-write-a-backward-compatible-migration

## Problem
Found by the code review of 2026-12-29 before the release of 3.0.0. The trigger was there before this branch.

The trigger on `dbo.Person` is `after insert, update`. When the old application deletes a person, nothing removes the phone from `dbo.PersonPhones`. Verified on SQL Server 2025 with migration 007 of DemoMSSQL: after `insert` and `delete` of person 5 the row `5, 555` is still in `dbo.PersonPhones`.

The old application does not know the new table, so it cannot delete the row itself. The phone of a deleted person stays for good, also after the breaking phase. It is personal data, which a delete is often meant to remove.

No page mentions deletes. A reader who adds a foreign key without a cascade should get Msg 547 for the delete of the old application instead (not run).

## Where
- `docs/deployment/zero-downtime.md:78`
- `docs/llms/rename-column.md` §18.5, "A column that moves to another table": since 1043 it has only the addresses of the scripts of 007, and what to keep of them
- `src/Demo/DemoMSSQL/Scripts/Migrations/007.migration.sql:48`

## Fix
Two ways, both run, see Notes:

1. The trigger is `after insert, update, delete` and removes all phones of the deleted persons. It needs a part of its own before `if not update(PhoneNumber) return`: `update()` is false in a delete, and `inserted` is empty.
2. A foreign key from `dbo.PersonPhones` to `dbo.Person` with `on delete cascade`. It stays after the breaking phase and holds for the new application too.

- [x] Which one? Proposal: the foreign key, because a table of phones without one is a poor example anyway. To check: the delete fires the second trigger, and the locks (1019, 1022). **Maintainer, 2026-12-31:** the foreign key with the cascade.

## Docs to update
- `docs/deployment/zero-downtime.md`, step 1
- `docs/llms/rename-column.md` §18.5
- The lists of the tests of 007: `docs/examples/table-split.md`, `docs/examples/index.md`, `docs/unit-testing/migration-tests.md`, `docs/llms/migrations.md` §8.6

## Done when
- [x] The question above is answered
- [x] DemoMSSQL has a migration test: the old application deletes a person with two phones, and no phone is left
- [x] Docs updated

## Notes
Measured on 2026-12-31 on SQL Server 2025 in a container, with the scripts 006 and 007 of the demo and plain SQL, without DbLive. On 2027-01-01 also on SQL Server 2017: the last row, and of the first one the delete of the old application, for a person with one phone.

| Migration 007 | The old application deletes a person with two phones | A delete after the breaking phase |
|---|---|---|
| as it was | 2 phones stay | the phone stays |
| the trigger also `after delete` | no phone stays | the phone stays: the trigger is dropped |
| a foreign key without a cascade | Msg 547 | Msg 547 |
| a foreign key with `on delete cascade` | no phone stays | no phone stays |

- The cascade fires the trigger of `dbo.PersonPhones`. The delete succeeds, and the phones of other persons stay as they are (verified).
- Locks: `create table` with the key takes Sch-M on `dbo.Person`, as `create trigger` of the same migration does (verified). The new table is empty, so there is nothing to check.
- Deadlocks: one application deleted and inserted persons, two connections wrote phones, on the same 200 of 5000 persons for 20 s. Victims of Msg 1205: 5 of about 4000 statements with the key, 2 of 3600 as it was, 4 of 3800 with the trigger. One run each: no large difference, not an exact comparison. The docs already ask both applications to retry Msg 1205 (1022).
- New with the key: a phone for a person who was just deleted fails with Msg 547. Without it the phone was inserted and had no person.
- A database that has the old 007 (verified on 2017 and 2025): `with check add constraint` fails with Msg 547 while phones without a person are there, `with nocheck` succeeds, and the cascade works for such a key.
- Migration 007 of the demo is edited in place, as in 1007. A database that has it applied (`LocalDeployTests`) has another checksum: drop it.

## Result
The demo and the docs, no change in DbLive.
- `007.migration.sql` of DemoMSSQL: `FK_PersonPhones_Person` with `on delete cascade` in the `create table`. `007.breaking.sql` did not change, the key stays.
- New test `007.old-app-deletes-are-synced.test.sql`. Without the key it fails: both phones of the person are still there.
- `docs/deployment/zero-downtime.md`, step 1, has the code of the demo (compared with a script) and says why the key and the cascade are needed; so does `docs/llms/rename-column.md` §18.5. The other pages name the test.
- Tests that pass: DemoMSSQL (29, without `LocalDeployTests`), DemoMSSQL.MSTest (28), DbLive.Tests (1233), DbLive.xunit.v3.Tests (25), the 9 of DbLive.MSSQL.Tests that deploy the demo. `llms-docs.cs` finds no error.
