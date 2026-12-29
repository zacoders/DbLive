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

It is a demo, but it is the one that shows how to test a procedure that rejects bad input, and readers copy it.

## Where
`src/Demo/DemoMSSQL/Scripts/Code/sales/AddOrder.sql:12`

## Fix
```sql
if @Quantity is null or @Quantity <= 0 throw 50010, 'Quantity must be positive.', 1;
if @PricePerUnit is null or @PricePerUnit < 0 throw 50012, 'Price must not be negative.', 1;
```

A SQL test for each, next to `AddOrder.rejects_zero_quantity.test.sql`.

- [ ] Is a price of 0 allowed (a gift)? The fix above allows it.

## Docs to update
None. Check that no page shows the procedure.

## Done when
- [ ] Both calls fail, each with a SQL test
- [ ] The tests of the demo projects pass

## Notes
- Not the subject of `rejected/0099-10-02-demo-add-order-exceeds-limit.md`, which is about parallel calls.
