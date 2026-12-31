---
type: docs
priority: low
created: 2026-12-29
closed: 2027-01-01
---
# Docs: the filter for the unique index of the old column blocks writes during the release

## Release note
None. The advice is new in this release (1019).

## Problem
Found by the code review of 2026-12-29 before the release of 3.0.0. The advice is new in this release (1019).

For a unique index on the old column the table split says: "Recreate it in the migration of the triggers: `create unique index ... with ( drop_existing = on )`". That migration runs in a transaction, and the statement has no `online = on`, so the table is locked from the start of the build to the commit.

Verified on SQL Server 2025: while the transaction with this statement is open, an insert of another session into `dbo.Person` waits (Msg 1222 with `set lock_timeout 500`).

On a small table nobody notices. On one with millions of rows the old application cannot write persons for the whole build, in a release that is meant to have no downtime. The same page wants the index of a large table in a migration of its own (`docs/deployment/zero-downtime.md:179`).

## Where
- `docs/deployment/zero-downtime.md:196`
- `docs/llms/rename-column.md` §18.5: done in 1043

## Fix
For a large table: a version of its own before the triggers, `TransactionWrapLevel: None`, `with ( drop_existing = on, online = on )`. `online` needs Enterprise or Developer edition or Azure SQL; on Standard edition the build blocks writes. The filter does not disturb the old application, so it can come earlier.

The recipe for renaming has `online = on` for all its indexes since 1043.

## Docs to update
- `docs/deployment/zero-downtime.md`, step 1

## Done when
- [x] The statement with `online = on` was run without a transaction while another session writes persons
- [x] Docs updated

## Notes
- Since 1027 (2026-12-31) the migration of the triggers on `zero-downtime.md` and in DemoMSSQL runs without a transaction. So there the lock ends with the build of the index, not with the migration, and `online = on` can stand in the same migration: no version of its own. The recipe in `rename-column.md` followed with 1043. The statement with `drop_existing = on, online = on` was measured there on 6 million rows: it runs for 3 to 6 s, a write waits 0.3 to 0.9 s. What is left is the statement on `zero-downtime.md`.
- **Maintainer, 2027-01-01:** `online = on` in the migration of the triggers, no version of its own. So the first item of "Done when" says "without a transaction" instead of "in a migration of its own".
- Verified on 2027-01-01 on SQL Server 2017 and 2025 (Developer), plain SQL without DbLive, `dbo.Person` of the demo with 6 million rows, one session reads and one inserts persons. Before each run the index was built again without the filter. How long the statement ran, and the longest wait of the two, ms (2017 / 2025, the two runs):

| Statement | Ran | Read waits | Write waits |
| --- | --- | --- | --- |
| `drop_existing = on, online = on` | 3137, 2762 / 3481, 3170 | 9, 9 / 39, 37 | 212, 61 / 201, 204 |
| the same with `online = off`, the default | 1275, 1293 / 1239, 1221 | 1279, 1293 / 1235, 1221 | 1283, 1434 / 1243, 1225 |

- Verified on both: the statement can run twice, so it needs no guard after a failed migration. It builds the index again (1.5 to 1.8 s).
- Verified on both: a second person without a phone fails with Msg 2601 before the statement and is inserted after it.
- Not run: Standard edition. Msg 1712 is from `docs/llms/rename-column.md`.
- Dead end: no build of the index, but a temporary default with a random value for the old column, as in 008 of DemoMSSQL. The build is expensive for a column that is about to be dropped. As it is in 008 the default does not fit 007 (verified on SQL Server 2025): the trigger of `dbo.Person` copies the random value to `dbo.PersonPhones` as the primary phone, so the insert of the real one fails, and a removed phone writes a second null into the old column (Msg 2601 both times). It works when the value has a mark that both triggers know (verified on 2017 and 2025), but the default, both triggers and the breaking script change, and the old application sees the value for a person without a phone. **Maintainer, 2027-01-01:** too complex, rolled back.

## Result
Docs only, `docs/deployment/zero-downtime.md`, step 1:
- The statement has `online = on` and stands before the triggers, as in `docs/llms/rename-column.md` §18.5, which had it since 1043. The page says what happens without the option and which editions have it.
- The sentence about an index of a large table is now about any other index: this one stays in the migration of the triggers.
