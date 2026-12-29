---
type: docs
priority: low
created: 2026-12-29
---
# The table split: rare deadlocks while the old and the new application run side by side

## Problem
Found while working on 1019.

DemoMSSQL migration 007 was released under load on 100 000 persons, on SQL Server 2017 and 2025. In 3 of 44 releases an insert of a person by the old application was the victim of a deadlock (Msg 1205), one or two inserts per release of 400 to 1200 statements (verified). The data stayed correct: no person whose old column and primary phone differ.

The old application writes only during `Default` and while both applications run, so the breaking script has no part in it. The cause is not known: the deadlock graph was not saved. A guess, not verified: the old application locks `dbo.Person`, then `dbo.PersonPhones` in the trigger; the new one locks them in the other order.

## Where
- `src/Demo/DemoMSSQL/Scripts/Migrations/007.migration.sql`, the two sync triggers
- `docs/deployment/zero-downtime.md`, step 1
- `docs/llms/rename-column.txt`, "A column that moves to another table"

## Fix
1. Repeat the release under load and read the deadlock graph (`system_health`).
2. Remove the cause if the triggers can do it, or say in the docs that both applications retry Msg 1205 while they run side by side.

- [ ] Is a retry in the application enough, as the docs already say for the breaking phase?

## Docs to update
- `docs/deployment/zero-downtime.md`
- `docs/llms/rename-column.txt` §18.5

## Done when
- [ ] The cause is known, from a deadlock graph
- [ ] The triggers or the docs are corrected
