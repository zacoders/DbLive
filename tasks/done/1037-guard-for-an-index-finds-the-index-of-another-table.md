---
type: docs
priority: low
created: 2026-12-29
closed: 2026-12-31
---
# Docs: the guard for an index finds an index of the same name on another table (SQL Server)

## Release note
None. Docs only.

## Problem
Found by the code review of 2026-12-29 before the release of 3.0.0. The guard was there before this branch.

`docs/llms/migrations.txt` §18.7 shows how to make an index migration re-runnable: `if not exists (select * from sys.indexes where name = ...)`. The name of an index is unique only within its table.

Verified on SQL Server 2025: `dbo.Invoices` has an index `IX_CustomerId`. The guard with this name before `create index IX_CustomerId on dbo.Orders2` finds it, and `dbo.Orders2` gets no index. The migration succeeds and is marked as applied, so nothing builds the index later.

DemoMSSQL has it right (`004.migration.sql:7`, since 0096-14).

## Where
`docs/llms/migrations.txt:203`

## Fix
`if not exists (select * from sys.indexes where object_id = object_id('dbo.Orders') and name = 'IX_Orders_CustomerId')`

## Docs to update
- `docs/llms/migrations.txt` §18.7

## Done when
- [x] Docs updated, no other page has the guard by the name alone

## Notes
Verified on 2026-12-31 on SQL Server 2017 and 2025 in containers, with plain SQL, without DbLive: `dbo.Invoices` and `dbo.Orders`, an index `IX_CustomerId` on `dbo.Invoices`. The guard by the name alone leaves `dbo.Orders` without the index. The guard with `object_id` creates it, and a second run changes nothing.

## Result
Docs only. `docs/llms/migrations.txt` §18.7 shows the guard with `object_id` and the name, and says why the name alone is not enough. A search for `sys.indexes` and for guards by name in the docs, the demos and the sources found no other place with the name alone. No tests: nothing that runs has changed.
