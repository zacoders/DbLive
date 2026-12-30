---
type: docs
priority: low
created: 2026-12-29
---
# Docs: the filter for the unique index of the old column blocks writes during the release

## Problem
Found by the code review of 2026-12-29 before the release of 3.0.0. The advice is new in this release (1019).

For a unique index on the old column the table split says: "Recreate it in the migration of the triggers: `create unique index ... with ( drop_existing = on )`". That migration runs in a transaction, and the statement has no `online = on`, so the table is locked from the start of the build to the commit.

Verified on SQL Server 2025: while the transaction with this statement is open, an insert of another session into `dbo.Person` waits (Msg 1222 with `set lock_timeout 500`).

On a small table nobody notices. On one with millions of rows the old application cannot write persons for the whole build, in a release that is meant to have no downtime. The same page wants the index of a large table in a migration of its own (`docs/deployment/zero-downtime.md:179`).

## Where
- `docs/deployment/zero-downtime.md:127`
- `docs/llms/rename-column.txt:259`

## Fix
For a large table: a version of its own before the triggers, `TransactionWrapLevel: None`, `with ( drop_existing = on, online = on )`. `online` needs Enterprise or Developer edition or Azure SQL; on Standard edition the build blocks writes. The filter does not disturb the old application, so it can come earlier.

The recipe for renaming says this for its own index already (`docs/llms/rename-column.txt:213`).

## Docs to update
- `docs/deployment/zero-downtime.md`, step 1
- `docs/llms/rename-column.txt` §18.5

## Done when
- [ ] The statement with `online = on` was run in a migration of its own while another session writes persons
- [ ] Docs updated

## Notes
- Since 1027 (2026-12-31) the migration of the triggers on `zero-downtime.md` and in DemoMSSQL runs without a transaction. So there the lock ends with the build of the index, not with the migration, and `online = on` can stand in the same migration: no version of its own. The recipe in `rename-column.txt` follows with 1043.
