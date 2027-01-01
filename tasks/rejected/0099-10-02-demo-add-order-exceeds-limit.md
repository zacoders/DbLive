---
type: bug
priority: low
created: 2026-12-25
rejected: 2026-12-25
---
# Demo: two parallel calls of sales.AddOrder exceed the limit of a customer

## Rejected
Rejected by the maintainer on 2026-12-25: it is a demo procedure, its logic is not that important. The fix below was written and tested, then reverted. The comment in the procedure stays and names the gap.

## Problem
`sales.AddOrder` of `DemoMSSQL` reads the total of the open orders of a customer, checks it against the limit of 10000, then adds the order. Two calls at the same time both read the total before either adds its order, and both pass. The comment in the procedure said so ("add customer-level locking if parallel calls happen").

Verified on SQL Server 2025: two sessions add one order of 6000 each for the same 200 customers. Customers over the limit:

| Isolation | Over the limit |
| --- | --- |
| `READ COMMITTED` | 17 of 200 |
| `READ COMMITTED` with `READ_COMMITTED_SNAPSHOT ON` (the default of Azure SQL) | 189 of 200 |
| `SERIALIZABLE` | 0 of 200, with 11 deadlocks |

It is a demo only, but people and agents copy its code.

## Where
`src/Demo/DemoMSSQL/Scripts/Code/sales/AddOrder.sql`

## Fix
An application lock of the customer (`sp_getapplock`, owned by the transaction) before the check of the limit. The demo has no table of customers, so there is no row to lock.

## Notes
- 2026-12-25: split out of 0099-10-01.
- With the lock, and the first order in an open transaction, the second one waits and is then rejected, with `READ_COMMITTED_SNAPSHOT` off and on (verified). Without the lock and with `READ_COMMITTED_SNAPSHOT ON` it is accepted at once.
- Not taken: `with (updlock, holdlock)` on the read of `dbo.Orders`. There is no index on `CustomerId`, so it would lock the orders of all customers.
- An open transaction of the first session does not show the bug at `READ COMMITTED`: the second session waits for the new row and then sees it (verified). A test has to hold a shared lock of the table instead (`tablock, holdlock`): both sessions can read, neither can insert. Such a test failed without the lock and passed with it.
- `DemoMSSQL` deploys at `Serializable`, so such a test connects with an `Application Name` of its own (0099-10).
