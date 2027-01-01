---
type: docs
priority: high
created: 2026-12-29
closed: 2026-12-31
---
# Docs: `breaking-changes.md` drops the sync triggers in the order that deadlocks

## Release note
None. Docs only, and the table split with two triggers is new in this release (1007).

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
- [x] The page has the order of `zero-downtime.md`, with the reason
- [x] No other page or demo has the old order

## Notes
- 1032 changes the same script.
- A transaction around the drops is not a fix: the script already runs in one (`TransactionWrapLevel: Migration`), and the deadlock needs it, because the script keeps the lock of the first drop while it waits for the second. 1019 measured `None` too and kept the transaction.
- **Maintainer, 2026-12-31:** swap the drops, as in 1019, and close this task before 1032.

## Result
Docs only. The script of `docs/deployment/breaking-changes.md` drops the trigger of the new table first and says why, and the page says that the application retries Msg 1205 or the breaking phase runs at a quiet time. A search for `drop trigger` in the docs, the demos and the sources found no other place with the old order. No tests: nothing that runs has changed, and the order was measured in 1019.
