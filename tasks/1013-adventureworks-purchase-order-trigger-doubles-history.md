---
type: bug
priority: low
created: 2026-12-28
---
# Demo AdventureWorks: the trigger uPurchaseOrderDetail writes a history row per line of the order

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
- [ ] A SQL test with two lines in the order gets one history row for the changed line
