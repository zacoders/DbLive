---
type: docs
priority: low
created: 2026-12-29
closed: 2026-12-29
---
# The table split: rare deadlocks while the old and the new application run side by side

## Release note
None. Docs only, and the table split with two triggers is new in this release (1007).

## Problem
Found while working on 1019.

DemoMSSQL migration 007 was released under load on 100 000 persons, on SQL Server 2017 and 2025. In 3 of 44 releases an insert of a person by the old application was the victim of a deadlock (Msg 1205), one or two inserts per release of 400 to 1200 statements (verified). The data stayed correct: no person whose old column and primary phone differ.

The old application writes only during `Default` and while both applications run, so the breaking script has no part in it. The cause is not known: the deadlock graph was not saved. A guess, not verified: the old application locks `dbo.Person`, then `dbo.PersonPhones` in the trigger; the new one locks them in the other order.

## Where
- `src/Demo/DemoMSSQL/Scripts/Migrations/007.migration.sql`, the two sync triggers
- `docs/deployment/zero-downtime.md`, step 1
- `docs/llms/rename-column.txt`, "A column that moves to another table"

## Fix
1. Repeat the release under load and read the deadlock graph.
2. Remove the cause if the triggers can do it, or say in the docs that both applications retry Msg 1205 while they run side by side.

- [x] Is a retry in the application enough, as the docs already say for the breaking phase? **Maintainer, 2026-12-29:** yes. Write it in the docs and close the task, with the cause of the failed insert not known.

## Docs to update
- `docs/deployment/zero-downtime.md`
- `docs/llms/rename-column.txt` §18.5

## Done when
- [x] The cause is known, from a deadlock graph: for two updates of the same person. For the insert of the report it is not, see Notes
- [x] The triggers or the docs are corrected

## Notes
Measured on 2026-12-29 on SQL Server 2017 and 2025 in containers, with `007.migration.sql` of the demo and plain SQL, without DbLive. The graphs are from an Extended Events session with `xml_deadlock_report`.

- **The guess is right for updates of the same person** (verified). Both applications changed the phones of the same 20 persons: 24 of about 5 700 updates were victims, of either application. Every graph has the same two locks: the old application holds `PK_Person` and waits for `PK_PersonPhones` in its trigger, the new one the other way round. No person whose old column and primary phone differ.
- **The insert of the report was not reproduced, and its cause is not known.** The guess does not explain it: the new application does not see a person whose insert is not committed.
  - 60 releases of 007 with 100 000 persons under load (48 on 2025, 12 on 2017): no deadlock. The load is written anew for this task, so it can differ from the one of 1019.
  - The two applications writing different persons, 100 and 100 000 rows: no deadlock in about 194 000 operations.
  - 140 times the migration against four writers that insert persons, on 2025: no deadlock.
- With 100 persons the trigger of `dbo.PersonPhones` scans that table, so a write of the new application waits for an open insert of the old one, about another person (verified on 2025). With 100 000 persons it seeks and does not wait.
- Dead end: `with (forceseek)` for `dbo.PersonPhones` in both triggers. 11 of about 2 200 updates of the same 20 persons were still victims.
- Not taken: an `instead of` trigger on `dbo.PersonPhones`, which could lock `dbo.Person` first. With such a trigger `scope_identity()` returns null to the application (verified in 1019).

## Result
Docs only, no change in DbLive or in the demo. `docs/deployment/zero-downtime.md`, step 1, and `docs/llms/rename-column.txt` §18.5 say that both applications retry Msg 1205 while they run side by side, why the triggers cannot prevent the deadlock, and that the old application needs the retry before the triggers are deployed. No tests: nothing that runs has changed.
