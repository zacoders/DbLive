---
type: chore
priority: medium
created: 2026-12-28
closed: 2026-12-28
---
# Demo AdventureWorks: procedures and triggers hide their errors in a log table

## Release note
None. Demo project only.

## Problem
Found while working on 1010.

The code of the demo AdventureWorks is the sample of Microsoft from the time of SQL Server 2005. Its 3 `HumanResources.uspUpdateEmployee*` procedures and 8 triggers catch every error, write it to `dbo.ErrorLog` with `dbo.uspLogError` and do not rethrow it:

- A procedure ends as if it had succeeded. The application believes that the data is saved.
- A trigger rolls back, and the application gets `The transaction ended in the trigger. The batch has been aborted.` (3609) instead of the error.

The application should write the log, not the database (maintainer, 2026-12-28), and the errors have to reach it. `docs/examples/index.md` offers the demo projects as templates, so we teach this code. No SQL test calls these procedures and triggers.

## Where
`src/Demo/AdventureWorks/AdventureWorks.Database/Scripts`:
- `Code/StoredProcedures/HumanResources.uspUpdateEmployee{HireInfo,Login,PersonalInfo}.sql`
- `Code/StoredProcedures/uspLogError.sql`, `uspPrintError.sql`
- `Code/Triggers`: `Production.iWorkOrder`, `Production.uWorkOrder`, `Purchasing.dVendor`, `Purchasing.iPurchaseOrderDetail`, `Purchasing.uPurchaseOrderDetail`, `Purchasing.uPurchaseOrderHeader`, `Sales.iduSalesOrderDetail`, `Sales.uSalesOrderHeader`; `HumanResources.dEmployee` has no `catch`, but it raises its error with severity 10, a message and not an error, and rolls back
- `Migrations/002.ErrorLog.sql`, `AfterDeploy/documentation.sql` (the descriptions of `ErrorLog`)

## Fix
Proposed to the maintainer and accepted, 2026-12-28:

- Remove the `catch` blocks. The procedure with a transaction gets `set xact_abort on`; in a trigger it is on by default.
- `dVendor` and `dEmployee` state their error with `throw`.
- Drop `uspLogError` and `uspPrintError` with breaking scripts of the `Code` folder, and `dbo.ErrorLog` with the breaking script of a new migration. `002.ErrorLog.sql` is applied and stays as it is.
- SQL tests: every changed procedure and trigger does its work, and its error reaches the caller.

## Docs to update
- `docs/examples/index.md` (the row of AdventureWorks)

## Done when
- [x] No procedure or trigger of the demo catches an error without a rethrow, and nothing writes to `ErrorLog`
- [x] SQL tests of each changed procedure and trigger; the tests of the errors fail on the old code
- [x] A database deployed from the old version loses `uspLogError`, `uspPrintError` and `ErrorLog` in the breaking deployment, not before
- [x] The tests of AdventureWorks pass, also the deployment test
- [x] `docs/examples/index.md` says where the schema comes from

## Notes
- 2026-12-28, verified on SQL Server 2025: the new tests on the old code. 13 of 22 fail: the 11 tests of an error in a procedure or a trigger, the test of `dEmployee`, and `Production.uWorkOrder.test.sql`. The two procedures without a transaction end without an error; the triggers give 3609 instead of their error.
- 2026-12-28: **the handler hid a bug of the sample.** `Production.uWorkOrder` did not fill `TransactionHistory.ActualCost`, which is `NOT NULL` without a default, so every change of `OrderQty` or `ProductID` of a work order failed, and the application got only 3609. Now it writes 0, as `iWorkOrder` does.
- 2026-12-28, verified on SQL Server 2025, a database deployed from the old version: after `Default` of the new version `ErrorLog`, `uspLogError` and `uspPrintError` are still there and nothing calls them, after `Breaking` they are gone, and a second `Default` and `Breaking` change nothing.
- `012.drop-error-log.sql` is only `select 1`: a breaking script needs a migration of its version, and there is nothing to add. The drop of the table is not in a breaking script of the `Code` folder, because tables belong to the migrations.
- `dbo.DatabaseLog` and its trigger `ddlDatabaseTriggerLog` stay: they audit DDL changes, not errors of the application.
- Found on the way: 1013.

## Result
- The 3 procedures and 8 triggers have no `catch`, `uspUpdateEmployeeHireInfo` has `xact_abort on`, `dVendor` and `dEmployee` use `throw`.
- `uspLogError` and `uspPrintError` are dropped by breaking scripts of the `Code` folder, `dbo.ErrorLog` by `012.breaking.sql`. Their descriptions are gone from `AfterDeploy/documentation.sql`.
- 22 SQL tests next to the code, with a `setup.test.sql` for the procedures and one for the triggers.
- `docs/examples/index.md`: where the schema comes from, and what the project shows now.
- `src/Demo/AdventureWorks/README.md` (asked by the maintainer, 2026-12-28): what differs from the original and why. The list of the changes was checked against `instawdb.sql` of Microsoft: the 71 tables and all other code objects are the same, but for `create or alter` and comments. The section "Do not copy this" lists what is bad in the code that stays; the maintainer decided on 2026-12-28 to describe it and not to rewrite it.

Tests: `AdventureWorks.Tests` 26, also the deployment test, `DbLive.Tests` 1218, `mkdocs build --strict`. The library did not change, so the other test projects were not run.
