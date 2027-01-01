---
type: bug
priority: high
created: 2026-12-27
closed: 2026-12-27
---
# The sync trigger of the table split loses what the new application writes

## Release note
**Docs: the sync trigger of the table split on the page "Zero-Downtime Deployment" lost data.** If you copied it from there or from DemoMSSQL, and the old and the new application still run side by side, check your copy. DbLive itself did not change.

- An update of any column of `dbo.Person`, of the name too, wrote the old phone over the one that the new application had written, or deleted it.
- The old column did not get the phones of the new application, so the old one did not see them, also after a rollback.

The page now has a trigger in each direction and a unique index that allows one primary phone per person. In your project, put the change into a new migration: an applied one must not be edited. The existing data needs a check too: compare the old column with the new table before the breaking phase drops the column.

More: https://zacoders.github.io/DbLive/deployment/zero-downtime/#step-1-write-a-backward-compatible-migration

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
Decided by the maintainer on 2026-12-27: a task of its own, with the check of the column, the sync back and a test of both, in the demo and on the page. On the same day: each trigger stops its own second call, and a unique index allows one primary phone per person (see Notes).

- [x] The trigger on `dbo.Person` changes `dbo.PersonPhones` only when `update(PhoneNumber)`. Not a comparison of the values: Section 18.5 says why
- [x] The copy of the rows fires the trigger with `set ModifiedUtc = ModifiedUtc`. With `update(PhoneNumber)` it would copy nothing, without an error: it has to set `PhoneNumber = PhoneNumber`, in 007 of the demo and in 008 of the page. This also makes 008 fail when `PhoneNumber` is already dropped; now it succeeds and copies no row (verified)
- [x] The sync back: a trigger on `dbo.PersonPhones` after insert, update and delete, which writes the primary phone to `dbo.Person.PhoneNumber`
- [x] The two triggers fire each other. Each stops its own second call: `if trigger_nestlevel(@@procid) > 1 return`, as in Section 18.5. Not `trigger_nestlevel` with the id of the other trigger: see Notes. `RECURSIVE_TRIGGERS` is only about a trigger that fires itself
- [x] A unique index on `dbo.PersonPhones ( PersonId ) where IsPrimary = 1`: with two primary phones the triggers write one number over the other
- [x] `007.breaking.sql` drops both triggers, before the column
- [x] A migration test: the new application changes, adds, removes and switches a primary phone, and `dbo.Person` follows
- [x] A migration test: a user that has only `execute` on a procedure writes a phone
- [x] A migration test: an `update` of another column of `dbo.Person` changes no phone

## Docs to update
- `docs/deployment/zero-downtime.md`, step 1. The warning about `OUTPUT` without `INTO` is now also about the new application, which writes to `dbo.PersonPhones`
- `docs/deployment/breaking-changes.md`: the snippet drops one trigger
- `docs/examples/table-split.md`: the text says that the trigger syncs the legacy column to the new table; the list of the files of the demo
- `docs/examples/index.md`: the list of the files of the demo
- `docs/unit-testing/migration-tests.md`, "Test the sync trigger": the direction back
- `docs/llms/migrations.txt` §8.6: the test of the direction back
- `docs/llms/rename-column.txt` §18.5: a column that moves to another table needs two triggers, and how they stop each other

## Done when
- [x] The new test fails with the trigger of today and passes with the fixed one
- [x] The tests of DemoMSSQL and DemoMSSQL.MSTest pass
- [x] The snippets of the page run as they are, and are the code of the demo
- [x] Docs updated

## Notes
- 1005 changes the same page: `OUTPUT` without `INTO`, and the drop in `008.breaking.sql` instead of 007.
- `src/DbLive.MSSQL.Tests/MigrationTestTests.cs` names `PersonPhones` too, but has scripts of its own, not the files of the demo: nothing to change there.
- 2026-12-27, maintainer: the guard is `trigger_nestlevel(@@procid) > 1` in each trigger, with the unique index. Considered, each verified on SQL Server 2025:
  - `trigger_nestlevel(object_id('<the other trigger>')) > 0`, the first plan of this task: `object_id` is `null` for a user that has only `execute` on the procedures, so the guard does nothing. The triggers call each other until Msg 217 (nesting level 32), and every write of a phone fails, of both applications. As `dbo` it works, so a test without such a user passes.
  - the same with `with execute as owner` on the triggers: works for that user. Not taken: a trigger that runs as another user is one more thing to know, and Section 18.5 has the guard with `@@procid`.
- 2026-12-27: without the unique index, a second primary phone of a person is overwritten with the first one at once (verified). With the index the insert fails with Msg 2601. The new application clears the old primary phone first, or switches both rows in one `update` (verified).
- 2026-12-27: `PhoneNumber` of `dbo.PersonPhones` is `not null` now. With a primary phone without a number the sync back writes `null` to `dbo.Person`, and the other trigger then deletes the row (it reads `null` as "the phone was removed"). Found by reading the code, not run.
- 2026-12-27, mistake in the first version of the test: a user with `select, insert, update, delete` on the tables sees the ids of their triggers, so the test passed with the guard by `object_id` (verified). The user of `007.execute-permission-is-enough.test.sql` has only `execute` on a procedure.
- 2026-12-27, dead end: an `update` of a second phone could write a stale primary phone back under `READ_COMMITTED_SNAPSHOT`, when the trigger does not filter by `IsPrimary = 1`. Tried with two sessions on SQL Server 2025, by `PersonId` and by the key of the row: the new phone stays with and without the filter. The filter stays, it saves writes.
- 2026-12-27: the `merge` fires for the write of the other trigger too, and writes the same number once more. The `ModifiedUtc` of that phone is then the time of the trigger, not the value of the new application.
- 2026-12-27: an `insert ... output` without `into` on `dbo.PersonPhones` fails with Msg 334, and when only the first trigger is dropped with the column, a write of a phone fails with Msg 207 (both verified on SQL Server 2017 and 2025). So the page has the breaking script now, and the warning names the new table.
- 2026-12-27: migration 007 of the demo is edited in place, as the page shows it. A database that has it applied already (`LocalDeployTests`) has another checksum: drop it.

## Result
The demo and the docs, no change in DbLive.
- `007.migration.sql` of DemoMSSQL: a trigger in each direction, each stops its own second call; the trigger of `dbo.Person` acts only on `update(PhoneNumber)`; the unique index `UX_PersonPhones_Primary`; the copy sets `PhoneNumber`. `007.breaking.sql` drops both triggers.
- Tests: `007.new-app-writes-are-synced`, `007.execute-permission-is-enough` and `007.other-columns-change-no-phone`, and a fourth person in the setup.
  - With the old trigger the first one fails on every row: the phones of the new application are overwritten or deleted, and the old column has none of them.
  - A test fails with each of these changes of the migration: no check of the column, no guard, the guard by the id of the other trigger, no `delete` in the sync back, no `Inserted` in it, the copy with `ModifiedUtc`. No test covers the unique index.
- `docs/deployment/zero-downtime.md`: the code of the demo (compared with `diff`; the page adds the index on `PersonId` and has the copy in 008), what to keep when the example is changed, `008.breaking.sql`. The other pages as listed above. `docs/llms/rename-column.txt` §18.5 has the two triggers in full: a comment in place of the `merge` would deploy and sync nothing.
- Verified on SQL Server 2017 and 2025, with the code taken from the page:
  - 007, 008, 008 again and `008.breaking.sql` run; 008 fails after the column is dropped.
  - Two writers of the old application, two of the new one, one of names and one of second phones for 20 s, with `READ_COMMITTED_SNAPSHOT` off and on: no person whose old column and primary phone differ. All of them on the same 20 persons, 1 to 2 % of the writes were deadlock victims (Msg 1205); on 1000 persons, 4 of 19 800 (one run, SQL Server 2025). With `READ_COMMITTED_SNAPSHOT` on, 13 inserts of a primary phone after a `not exists` check failed with Msg 2601: the unique index did its work. Without the check of the column the writer of names had 20 deadlocks instead of 4.
- The tests of DemoMSSQL (21), DemoMSSQL.MSTest (20), DbLive.Tests (1218), DbLive.MSSQL.Tests (311) and DbLive.xunit.v3.Tests (25) pass.
