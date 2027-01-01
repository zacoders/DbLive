---
type: bug
priority: low
created: 2026-12-29
rejected: 2026-12-29
---
# Demo AdventureWorks: the sales order triggers fail on a new line and keep wrong totals

## Rejected
Maintainer, 2026-12-29: rejected. AdventureWorks is a sample of Microsoft, and we do not have to fix everything in it. The triggers stay as they are, and the README of the demo lists the wrong totals under "Do not copy this"; a code review does not report them again.

- The insert that fails (1) needs an order dated from July 2003 to June 2004, the accounting year in the code of the demo. An order of today does not get there, and since 1012 the error reaches the caller.
- Correct totals (2) need the logic of the trigger rewritten, and the README already says not to copy business logic in triggers. 1012 and 1013 did not rewrite logic: they removed the `CATCH` blocks and a join, and filled a missing column.

## Problem
Found by a code review of the branch `more-test-frameworks`, after 1018 to 1022 were closed.

The triggers `Sales.iduSalesOrderDetail` and `Sales.uSalesOrderHeader` have bugs of the sample of Microsoft. 1012 removed only their `CATCH` blocks, and the tests of the demo change one line of one shipped order, which does not show them. All verified on SQL Server 2025 with the rows of `Triggers/setup.test.sql`.

### 1. A line cannot be added to the first order of a territory
An order that is not shipped, in a territory without shipped orders in the accounting year. The insert of a line fails:

```text
Msg 515, Procedure uSalesOrderHeader, Line 45
Cannot insert the value NULL into column 'SalesYTD', table 'Sales.SalesTerritory'; column does not allow nulls. UPDATE fails.
```

`SUM` over no rows is `NULL`. The update of `Sales.SalesPerson` in the same trigger has the same query and a `NOT NULL` column too (not tried).

The original fails here as well, but its `CATCH` block hid the reason.

### 2. The totals are wrong
| Statement | Total | Is | Should be |
| --- | --- | --- | --- |
| An `insert` of two lines, 20 and 100 | `TotalPurchaseYTD` of the person | 100 | 120 |
| A `delete` of the line of 100 | `SubTotal` of the order, `SalesYTD` of the territory | 120 | 20 |
| An `update` of only `CarrierTrackingNumber`, line of 30 | `TotalPurchaseYTD` | goes down by 30, from 10 to -20 | does not change |

Why, read in the code:
- **Two lines:** an `UPDATE ... FROM` changes a person once, with one of the joined lines.
- **Delete:** `SubTotal` is computed only for the orders in `inserted`, which is empty then.
- **Another column:** the amount of `inserted` is added only when a column of the price changes, but the one of `deleted` is always taken away.

## Where
In `src/Demo/AdventureWorks/AdventureWorks.Database/Scripts/Code/Triggers/`:
- `Sales.uSalesOrderHeader.sql:35` and `:47`: the two `SUM`
- `Sales.iduSalesOrderDetail.sql:38` and `:60`: the two changes of `TotalPurchaseYTD`; `:57`: the orders whose `SubTotal` is computed

## Fix
- [ ] Fix all of it, or only 1 and list the rest in the README under "Do not copy this"? "The rest of the code is as Microsoft wrote it. We keep it", but 1012 and 1013 fixed the bugs they found. Proposal: fix all of it, as they did.

With the proposal:
1. `ISNULL(SUM(...), 0)` in both updates of `Sales.uSalesOrderHeader`.
2. `SubTotal` for the orders in `inserted` and in `deleted`, also with `ISNULL`: without it a `delete` of the last line would fail, because `SubTotal` is `NOT NULL`.
3. One change of `TotalPurchaseYTD` for each person, by the sum of `inserted` minus the sum of `deleted`.

## Docs to update
- `src/Demo/AdventureWorks/README.md` ("All changes")

## Done when
- [ ] SQL tests next to the triggers, each fails without the fix: a line of an order in a territory without shipped orders, two lines in one `insert`, a `delete` of one line and of the last one, an `update` of only `CarrierTrackingNumber`
- [ ] The update of `Sales.SalesPerson` has a test too
- [ ] README updated

## Notes
- `tasks/ideas/adventureworks-redesigned.md` would remove these triggers. It is not decided, and people copy from the demo until then.
- Not looked at: a deleted line of a purchase order. Its triggers are only for `INSERT` and `UPDATE`.
