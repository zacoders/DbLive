---
created: 2026-12-28
---
# AdventureWorks as we would design it with DbLive

## Idea
The same domain as the AdventureWorks demo, designed the way DbLive recommends (`docs/database-as-service.md`). Today's demo shows how DbLive handles an old schema, and its README has to say "Do not copy this". This one would be the project to copy.

Came up 2026-12-28 while working on 1012 (chat with the maintainer), after the list of what is bad in the original: logic in triggers, hard-coded dates, scalar functions with queries, `tinyint` counters.

What the maintainer wants:
- **No triggers.** Applications use the database through procedures.
- **Logic that keeps the data consistent**, which is in the triggers now, is written out in the procedures.
- **Most of the rest is left out**, not moved to procedures. The docs say the same: procedures are the interface, not a place for business logic.

## Why
People take AdventureWorks as a model, and real databases get built like it. A small example of the same domain without its mistakes says more than a list of warnings.

## What could happen to the triggers
A first proposal, not decided. The demo has 10 triggers:

| Now in a trigger | Triggers | Proposal |
|---|---|---|
| `SubTotal` of an order | `iduSalesOrderDetail`, `iPurchaseOrderDetail`, `uPurchaseOrderDetail` | The procedure that changes the lines sets it in the same transaction, or it is not stored and the query computes it |
| A row in `TransactionHistory` | the same three, `iWorkOrder`, `uWorkOrder` | Keep it only if the history of stock is part of the example. Then the procedure writes it |
| `SalesYTD` of a sales person and a territory | `uSalesOrderHeader` | Leave out the column. A report computes it for the period it is asked for |
| `TotalPurchaseYTD` in the XML of a person | `iduSalesOrderDetail`, `iuPerson` | Leave out, with the XML column |
| `RevisionNumber` of an order | `uSalesOrderHeader`, `uPurchaseOrderHeader` | Leave out, or `rowversion` if the example shows optimistic concurrency |
| `ModifiedDate` of a line | `uPurchaseOrderDetail` | The procedure sets it |
| "Vendors and employees cannot be deleted" | `dVendor`, `dEmployee` | There is no procedure that deletes them. The application may only execute procedures, so it cannot run a `DELETE` of its own |

## What else would be different
- Versioned procedure names (`AddSalesOrder_v1`), without the prefixes `usp` and `ufn`.
- `datetime2` in UTC, `decimal` instead of `money`, `int` for counters.
- No values in the code that get old, such as the accounting year.
- Joins or inline table-valued functions instead of scalar functions with a query.
- SQL tests for every procedure, including the errors.

## Open questions
- [ ] A new project next to the old one, or the old one changed step by step? The steps would show what owners of such a database need: how to leave this design without stopping the application. First the procedures, then the application moves to them, then a breaking script drops the triggers.
- [ ] If step by step: while the old application still writes to the tables, the triggers stay, and they also fire for the new procedures. `SubTotal` comes out right twice, but a history row would be written twice. How does a trigger know that a procedure did the work?
- [ ] How much of the 71 tables? Sales orders with their customers and products may be enough to show everything above.
- [ ] If it is a new project, does the old demo stay? It is the only large schema in the repository, and the tests of the deployment use it.
- [ ] Is a new project needed at all, or does DemoMSSQL already show this, and only lacks a richer domain?

## See also
- `src/Demo/AdventureWorks/README.md`, "Do not copy this"
- `tasks/done/1012-adventureworks-errors-swallowed-by-a-log-table.md`
- `tasks/done/1013-adventureworks-purchase-order-trigger-doubles-history.md`: a bug in one of these triggers, fixed in the old demo
- `tasks/done/1008-add-dblive-to-an-existing-database.md`: the start of the way for an existing database
- `src/Demo/DemoMSSQL/Scripts/Migrations/007.execute-permission-is-enough.test.sql`: an application that may only execute procedures
