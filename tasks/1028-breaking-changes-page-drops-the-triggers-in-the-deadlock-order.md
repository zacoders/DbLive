---
type: docs
priority: high
created: 2026-12-29
---
# Docs: `breaking-changes.md` drops the sync triggers in the order that deadlocks

## Problem
Found by the code review of 2026-12-29 before the release of 3.0.0.

The first example of `docs/deployment/breaking-changes.md` drops `TMP_DataMigration_Person_To_PersonPhones` first and `TMP_DataMigration_PersonPhones_To_Person` second. A write of the new application locks `dbo.PersonPhones` and then, in its trigger, `dbo.Person`; the script takes its locks in the other order.

1019 measured it under load: a deadlock (Msg 1205) in 11 of 12 releases with this order and in 2 of 16 with the other one. It corrected `zero-downtime.md`, `rename-column.txt` and DemoMSSQL and missed this page. The second drop came to the page in this branch (1007).

A reader who copies the script gets the deadlock in production, in the breaking phase, while the new application runs.

## Where
`docs/deployment/breaking-changes.md:22` and `:25`

## Fix
Swap the two drops and take over the comment of `docs/deployment/zero-downtime.md:248`.

## Docs to update
- `docs/deployment/breaking-changes.md` ("Breaking scripts of migrations")

## Done when
- [ ] The page has the order of `zero-downtime.md`, with the reason
- [ ] No other page or demo has the old order

## Notes
- 1032 changes the same script.
