---
type: bug
priority: low
created: 2026-12-25
closed: 2026-12-25
---
# Demo: change_quantity writes a wrong total when two sessions change one invoice

## Release note
None. Demo project only.

## Problem
`change_quantity` of the PostgreSQL demo updates an invoice line, then sets the total of the invoice to the sum of its lines. When two sessions change two lines of one invoice at the same time, the second one computes the sum before the first one commits, waits for the row of the invoice, and then writes its old sum.

Verified on PostgreSQL 18: session 1 runs `call change_quantity(1, 3)` in an open transaction, session 2 `call change_quantity(2, 2)`, session 1 commits. The total is 2.97, the sum of the lines is 4.95.

It is a demo only, but people and agents copy its code.

## Where
`src/Demo/Demo.PostgreSQL.Chinook/Scripts/Code/change_quantity.sql`

## Fix
Lock the row of the invoice before the change of the line (`select ... for update`), so that the second session waits before it computes the sum.

`sales.AddOrder` of `DemoMSSQL` has the same kind of gap, and its comment says so ("add customer-level locking if parallel calls happen").
- [x] Fix `sales.AddOrder` too, or leave it with its comment? Leave it (maintainer, 2026-12-25): `rejected/0099-10-02-demo-add-order-exceeds-limit.md`.

## Done when
- [x] Fixed

## Notes
- 2026-12-25: found while writing the demo tests of 0099-10.
- An open transaction is not needed (verified on PostgreSQL 18): two sessions with 100 calls each, every call in a transaction of its own, left a wrong total in 8 of 15 rounds, and in 0 of 15 with the fix.
- The old procedure had a deadlock too (verified): session 1 changes line 1 and holds the invoice, session 2 holds line 2 and waits for the invoice, session 1 changes line 2.
- Not taken, both verified: the lock of the invoice after the change of the line, and `total = total + <difference>`. The total is right with both, but the deadlock stays. So the invoice is locked first.
- At `repeatable read` the second session fails with "could not serialize access due to concurrent update" and writes no wrong total (verified, old procedure).
- 2026-12-25: no test with two sessions stays in the repository (maintainer): the logic of a demo procedure is not worth it. Two such tests, of the total and of the deadlock, failed before the fix and passed with it, then were removed.

## Result
`change_quantity` locks the invoice of the line (`for update of i`) before it changes the line. The tests that were there before cover the procedure in one session.
