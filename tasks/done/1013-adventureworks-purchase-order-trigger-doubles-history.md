---
type: bug
priority: low
created: 2026-12-28
closed: 2026-12-28
---
# Demo AdventureWorks: the trigger uPurchaseOrderDetail writes a history row per line of the order

## Release note
None. Demo project only.

## Problem
Found while working on 1012.

The trigger `Purchasing.uPurchaseOrderDetail` writes a row to `Production.TransactionHistory` for each changed line of a purchase order. It joins `inserted` with `Purchasing.PurchaseOrderDetail` by `PurchaseOrderID` alone, so it writes the row once for every line of the order. Verified on SQL Server 2025: an order with two lines, the quantity of one changed, gives two equal rows instead of one.

The code comes from the sample of Microsoft. The demo has a test of this trigger with one line in the order, which does not show it.

## Where
`src/Demo/AdventureWorks/AdventureWorks.Database/Scripts/Code/Triggers/Purchasing.uPurchaseOrderDetail.sql`, the `INNER JOIN` of the first `INSERT`

## Fix
Remove the join: it takes no column from the table.

## Docs to update
- `src/Demo/AdventureWorks/README.md` ("All changes")

## Done when
- [x] A SQL test with two lines in the order gets one history row for the changed line

## Notes
- 2026-12-28, verified on SQL Server 2025: the new test on the old trigger fails with `Expected 1 row(s), but 2 received`, and passes after the fix.
- The other triggers that write to `TransactionHistory` do not have this bug: `iPurchaseOrderDetail` and `iduSalesOrderDetail` join the header of the order, one row for each line, and the triggers on work orders have no join.

## Result
- `Purchasing.uPurchaseOrderDetail` writes the history from `inserted` alone: one row for each changed line.
- New test `Purchasing.uPurchaseOrderDetail.order_with_two_lines.test.sql`, which also checks that `SubTotal` counts both lines.
- `src/Demo/AdventureWorks/README.md`: the trigger is in "All changes".
- `tasks/ideas/adventureworks-redesigned.md`: the link to this task.

Tests: `AdventureWorks.Tests` 27, also the deployment test. The library did not change, so the other test projects were not run.
