---
type: docs
priority: high
created: 2026-12-29
---
# Docs: the migration test of a copy passes when the copy does nothing

## Problem
Found by the code review of 2026-12-29 before the release of 3.0.0.

`docs/deployment/zero-downtime.md` creates the sync triggers in migration 007 and copies the phones in migration 008, and tells the reader to test the copy with a migration test. The setup of the test of 008 runs after 007, so the trigger is on when it inserts the persons, and the trigger fills `dbo.PersonPhones`. The test passes whatever the copy does.

Verified on SQL Server 2025 with DbLive of this branch: 007 as on the page, `select 1;` as `008.migration.sql`, two persons with a phone in `008.setup.test.sql`, a test that expects both phones.

| Setup | Result |
| --- | --- |
| inserts the persons | passes |
| `disable trigger` before the inserts, `enable trigger` after them | fails: `Expected 2 row(s), but 0 received.` |

After the breaking phase the new table has the only copy of the phones, so a wrong copy that this test should find loses them in production.

The page names DemoMSSQL as the example. It does not show the problem: there the copy is in 007 itself, and the setup runs before the trigger exists.

`docs/llms/rename-column.txt:170` says it ("The setup switches the trigger off"). The pages for people do not.

## Where
- `docs/deployment/zero-downtime.md:177`
- `docs/unit-testing/migration-tests.md:87` ("Test the sync triggers"), or its "Rules"
- `docs/examples/table-split.md:73`

## Fix
Say it on the three pages, with the setup on `zero-downtime.md`:

```sql
-- Migrations/008.setup.test.sql
-- Rows as they were before migration 007. With the trigger on, it would copy the phones here and leave nothing for 008.
disable trigger dbo.TMP_DataMigration_Person_To_PersonPhones on dbo.Person;
go
insert into dbo.Person ...;
go
enable trigger dbo.TMP_DataMigration_Person_To_PersonPhones on dbo.Person;
```

And how to see that the test is worth something: it fails with an empty copy.

## Docs to update
The three pages above.

## Done when
- [ ] The setup on the page was run: the test passes with the copy of the page and fails with an empty one
- [ ] Docs updated
