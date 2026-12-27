---
type: bug
priority: high
created: 2026-12-27
---
# The sync trigger of the table split loses what the new application writes

## Problem
Found while working on 1005.

The table split moves `dbo.Person.PhoneNumber` to `dbo.PersonPhones` and keeps both in sync with the trigger `dbo.TMP_DataMigration_Person_To_PersonPhones`. While the old and the new application run side by side, the trigger loses data. It is in DemoMSSQL and in `docs/deployment/zero-downtime.md`, from where users copy it.

Verified on 2026-12-27 on SQL Server 2025, with the trigger of the page and plain SQL, without DbLive:

- **It fires on every `update` of `dbo.Person`**, not only of `PhoneNumber`, and writes the old column over the new table:
  - the new application changed the primary phone from `111` to `999`; then an `update` of only `FirstName` set it back to `111`;
  - the new application added a primary phone for a person who had none; the same `update` of `FirstName` deleted it.

  Any application can send that `update`, the new one too.
- **It works in one direction.** `dbo.Person.PhoneNumber` does not get what the new application writes to `dbo.PersonPhones`. The old application reads the old phone, and after a rollback of the application the new phones are gone for it. The page says about that rollback "leave the database as it is: it still serves the old version". `docs/examples/table-split.md` draws the trigger with arrows in both directions.

No test finds it: `007.old-app-writes-are-synced.test.sql` checks only what the old application writes to `PhoneNumber`.

## Where
- `src/Demo/DemoMSSQL/Scripts/Migrations/007.migration.sql:19` (the trigger) and its last statement (the copy)
- `docs/deployment/zero-downtime.md`, step 1: the snippets of 007 and 008

## Fix
Decided by the maintainer on 2026-12-27: a task of its own, with the check of the column, the sync back and a test of both, in the demo and on the page.

- [ ] The trigger on `dbo.Person` changes `dbo.PersonPhones` only when `update(PhoneNumber)`. Not a comparison of the values: Section 18.5 says why
- [ ] The copy of the rows fires the trigger with `set ModifiedUtc = ModifiedUtc`. With `update(PhoneNumber)` it would copy nothing, without an error: it has to set `PhoneNumber = PhoneNumber`, in 007 of the demo and in 008 of the page. This also makes 008 fail when `PhoneNumber` is already dropped; now it succeeds and copies no row (verified)
- [ ] The sync back: a trigger on `dbo.PersonPhones` after insert, update and delete, which writes the primary phone to `dbo.Person.PhoneNumber`
- [ ] The two triggers fire each other. Each has to stop when the other one called it (`trigger_nestlevel` with the id of the other trigger). `RECURSIVE_TRIGGERS` is only about a trigger that fires itself
- [ ] `007.breaking.sql` drops both triggers, before the column
- [ ] A migration test: the new application changes, adds and removes a primary phone, and `dbo.Person` follows; an `update` of another column of `dbo.Person` changes no phone

## Docs to update
- `docs/deployment/zero-downtime.md`, step 1
- `docs/examples/table-split.md`: the text says that the trigger syncs the legacy column to the new table; the list of the files of the demo
- `docs/unit-testing/migration-tests.md`, "Test the sync trigger": the direction back
- `docs/llms/migrations.txt` §8.6, if the names of the demo files change
- `docs/llms/rename-column.txt` §18.5 is for a renamed column and has the trigger in both directions. For a column that moves to another table it has only the steps: does it need a word about two triggers?

## Done when
- [ ] The new test fails with the trigger of today and passes with the fixed one
- [ ] The tests of DemoMSSQL and DemoMSSQL.MSTest pass
- [ ] The snippets of the page run as they are, and are the code of the demo
- [ ] Docs updated

## Notes
- 1005 changes the same page: `OUTPUT` without `INTO`, and the drop in `008.breaking.sql` instead of 007.
- `src/DbLive.MSSQL.Tests/MigrationTestTests.cs` names `PersonPhones` too, but has scripts of its own, not the files of the demo: nothing to change there.
