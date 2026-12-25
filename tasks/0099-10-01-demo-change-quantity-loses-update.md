---
type: bug
priority: low
created: 2026-12-25
---
# Demo: change_quantity writes a wrong total when two sessions change one invoice

## Problem
`change_quantity` of the PostgreSQL demo updates an invoice line, then sets the total of the invoice to the sum of its lines. When two sessions change two lines of one invoice at the same time, the second one computes the sum before the first one commits, waits for the row of the invoice, and then writes its old sum.

Verified on PostgreSQL 18: session 1 runs `call change_quantity(1, 3)` in an open transaction, session 2 `call change_quantity(2, 2)`, session 1 commits. The total is 2.97, the sum of the lines is 4.95.

It is a demo only, but people and agents copy its code.

## Where
`src/Demo/Demo.PostgreSQL.Chinook/Scripts/Code/change_quantity.sql`

## Fix
Lock the row of the invoice before the change of the line (`select ... for update`), so that the second session waits before it computes the sum. Not tried yet.

`sales.AddOrder` of `DemoMSSQL` has the same kind of gap, and its comment says so ("add customer-level locking if parallel calls happen").
- [ ] Fix `sales.AddOrder` too, or leave it with its comment?

## Done when
- [ ] Fixed, with a C# test with two sessions in `InvoiceProceduresTests` that fails without the fix

## Notes
- 2026-12-25: found while writing the demo tests of 0099-10.
