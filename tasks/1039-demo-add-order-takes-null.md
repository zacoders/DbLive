---
type: bug
priority: low
created: 2026-12-29
---
# Demo DemoMSSQL: `sales.AddOrder` takes a null quantity or price

## Problem
Found by the code review of 2026-12-29 before the release of 3.0.0.

`if @Quantity <= 0 throw ...` is not true for `null`, and the limit check `@openTotal + @OrderTotal > 10000` is not either. The columns allow `null`. Verified on SQL Server 2025 with the procedure and tables with the same columns:

| Call | Result |
| --- | --- |
| `@Quantity = null, @PricePerUnit = 10` | no error, an order with `TotalAmount = null` |
| `@Quantity = 1, @PricePerUnit = null` | no error, an order with `TotalAmount = null` |

Such an order never counts towards the limit of 10000.

The procedure itself is the larger problem: it holds business rules (a limit, a total, a check of the quantity), which DbLive advises against ("Procedures are not business logic" in `docs/database-as-service.md`), and readers copy it.

## Where
- `src/Demo/DemoMSSQL/Scripts/Code/sales/AddOrder.sql` and its two tests
- `src/Demo/DemoMSSQL.Tests/OrderProceduresTests.cs`

## Fix
Replace `sales.AddOrder` with `sales.SaveOrder`, which only stores what the application passes: the columns of the order, and its items as a table-valued parameter.

- The table type `sales.SaveOrder_OrderItems` belongs to the procedure and is created in the same file. Its columns are `not null`, so an item without a quantity or a price does not reach the procedure.
- `@OrderId` is `null` for a new order, and returns its id. Otherwise the order with this id is updated.
- The items are saved with one `merge` by `ProductId`, the primary key of the type: an order has one item per product.
- `SaveOrder.breaking.sql` drops `sales.AddOrder`.

## Docs to update
- `docs/examples/index.md`, "Worth a look in DemoMSSQL"
- `src/Demo/AdventureWorks/README.md`, the link to `AddOrder.sql`

## Done when
- [x] An item with a null quantity or price is an error
- [x] SQL tests: a new order, an updated order, the id of an item stays, an unknown order
- [x] The C# test passes the items as a table-valued parameter
- [x] The tests of the demo projects pass
- [x] Docs updated
- [ ] The maintainer has looked at the procedure

## Notes
- Not the subject of `rejected/0099-10-02-demo-add-order-exceeds-limit.md`, which is about parallel calls. The limit is gone with `AddOrder`.
- 2027-01-01, decision of the maintainer: replace the procedure instead of adding checks to it. Business logic does not belong in procedures, and readers may repeat it. `SaveOrder` takes the items as a table-valued parameter, whose type is bound to the procedure and created in its file.
- The type is created with `if type_id(...) is null`, not dropped and created again: a type cannot be dropped while a procedure uses it (verified, Msg 3732), and a drop of the procedure would lose its grants. So an edit of the columns does not reach a database that has the type: other columns are a new contract, with a new name for the procedure and the type.
- Verified on SQL Server 2025 with `sqlcmd`, in a database with the old `sales.AddOrder`: `SaveOrder.sql` runs twice, `AddOrder` stays until `SaveOrder.breaking.sql`, which also runs twice. A null quantity and a null price in the type fail with Msg 515.
- 2027-01-01, decision of the maintainer: `merge` for the items, not `delete` and `insert`. An item that stays in the order keeps its `OrderItemId`.
- The target of the `merge` is a CTE with the items of the order. Verified on SQL Server 2025 with 100000 items of 20000 orders: a save reads 34 pages of `dbo.OrderItems` and leaves the items of the other orders alone.
- No `holdlock`: the row of the order is locked before the `merge`. Verified with `READ_COMMITTED_SNAPSHOT ON`: 6 sessions, 1500 saves of the same order each, with random items: no error, no product twice.
- The same product twice in the parameter fails with Msg 2627 (verified).
