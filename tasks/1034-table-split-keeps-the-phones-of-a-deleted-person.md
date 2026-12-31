---
type: docs
priority: medium
created: 2026-12-29
---
# The table split: the phones of a person that the old application deletes stay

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
Two ways, neither run yet:

1. The trigger is `after insert, update, delete` and removes all phones of the deleted persons. It needs a part of its own before `if not update(PhoneNumber) return`: `update()` is false in a delete, and `inserted` is empty.
2. A foreign key from `dbo.PersonPhones` to `dbo.Person` with `on delete cascade`. It stays after the breaking phase and holds for the new application too.

- [ ] Which one? Proposal: the foreign key, because a table of phones without one is a poor example anyway. To check: the delete fires the second trigger, and the locks (1019, 1022).

## Docs to update
- `docs/deployment/zero-downtime.md`, step 1
- `docs/llms/rename-column.md` §18.5

## Done when
- [ ] The question above is answered
- [ ] DemoMSSQL has a migration test: the old application deletes a person with two phones, and no phone is left
- [ ] Docs updated
