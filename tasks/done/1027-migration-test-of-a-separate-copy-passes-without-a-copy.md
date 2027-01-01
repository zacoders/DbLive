---
type: docs
priority: high
created: 2026-12-29
closed: 2026-12-31
---
# Docs: the migration test of a copy passes when the copy does nothing

## Release note
None. Docs and a demo project only.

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

`docs/llms/rename-column.txt:177` says it ("The setup switches the trigger off"). The pages for people do not.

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
- [x] The setup on the page was run: the test passes with the copy of the page and fails with an empty one
- [x] Docs updated

## Notes
- Decision of the maintainer, 2026-12-31: migration 007 of DemoMSSQL runs without a transaction and copies the phones in batches. It stays one migration, so its setup still runs before the trigger exists, and its tests find a wrong copy.
- Verified on SQL Server 2025 with the setup of DemoMSSQL (2500 persons with ids from -2499 to 0): without the copy 0 phones, with the first batch only 1000, with a start from id 0 only 1. After a stop behind the first batch the whole script runs again and copies all 2500, none twice.
- Verified on SQL Server 2025: in one transaction, `create trigger` holds a `Sch-M` lock on `dbo.Person` until the commit; reads and writes wait (Msg 1222 with a `lock_timeout`).
- Verified on SQL Server 2025, 100000 persons: the locks of a batch of 1000 never escalate on `dbo.Person`. On `dbo.PersonPhones` 6 do, because the `merge` of the trigger scans the table while it is small. The index `IX_PersonPhones_PersonId` does not change that (6 with it, 6 without): the `merge` seeks in `UX_PersonPhones_Primary` or scans. With `dbo.PersonPhones pp with ( forceseek )` in the trigger there are none, and the migration takes 7 s instead of 11 s (one run each).
- Decision of the maintainer, 2026-12-31: `forceseek` goes into the trigger, in DemoMSSQL and on the page.
- Decision of the maintainer, 2026-12-31: the page does the same as DemoMSSQL, one migration 007 with the loop at its end. So the test of the copy on `zero-downtime.md` needs no `disable trigger`.
- Verified on SQL Server 2017 and 2025 with the command `test` of DbLive of this branch, with the scripts taken from the text of the pages:

| Project | SQL tests |
| --- | --- |
| `zero-downtime.md`: 007 with the setup and the 6 migration tests of DemoMSSQL | pass, the deployment test too |
| the same without the loop | all 6 fail |
| the loop in 008, the setup of "Fix" switches the trigger off | passes, the deployment test too |
| the same with `select 1;` as 008 | fails |
| the same with `select 1;` as 008 and the trigger left on | passes: the problem of this task |

- Verified on SQL Server 2017 and 2025, 100000 persons, with `forceseek`: no lock escalation on both tables, and a second run of 007 succeeds.
- Decision of the maintainer, 2026-12-31: the docs do not teach to split the change into several migrations, one is better. So the setup of "Fix" is on no page.
- Verified on PostgreSQL 13, 18 and 19 with the command `test`: the column, the trigger and the copy in batches fit into one migration there too, as one `do` block with `TransactionWrapLevel: None` and a `commit` after the trigger and after each batch. Without the loop the test of the copy fails.

## Result
- DemoMSSQL: migration 007 runs without a transaction, each of its steps can run twice, and it copies the phones in batches of 1000. New: `IX_PersonPhones_PersonId`, `forceseek` in the trigger of `dbo.Person`, 2500 persons in the setup and `007.all-batches-are-copied.test.sql`.
- `zero-downtime.md`: one migration 007 instead of 007 and 008, `007.breaking.sql` instead of `008.breaking.sql`, and why the copy stays in the migration of the triggers.
- `table-split.md`: the same, and on PostgreSQL one `do` block for the whole migration.
- `migration-tests.md` and `docs/llms/migrations.txt` §8.6: see the test of a copy fail once. `docs/llms/rename-column.txt` §18.5: when the copy can be in the version of the trigger, and `forceseek`.
