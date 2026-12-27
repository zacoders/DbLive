---
type: docs
priority: medium
created: 2026-12-27
---
# The recipe for renaming a column leaves out what a real column needs

## Problem
Found while working on 1004.

A new agent renamed `Users.Name` to `FullName` on SQL Server without downtime, from the reference alone. It succeeded, but had to work these out by itself, because Section 18.5 in `docs/llms/migrations.txt` does not have them:

- **No example of a sync trigger.** The section names a file of DemoMSSQL, which an agent with only the reference does not have. `docs/deployment/zero-downtime.md` has a trigger, for a column that moves to another table, in one direction.
- **The old column is `not null`.** The new application inserts rows without it, and the insert fails before an `after` trigger runs. The agent made the old column nullable and added a check that one of the two has a value.
- **The old column has a check constraint**, which has to be dropped and added again around `alter column`.
- **A large table.** The section puts the column and the copy of the rows into one migration. Section 18.7 has the copy in batches, in a version of its own, and 18.5 does not refer to it.
- **A migration test of the copy, when the trigger is there already** (a version of its own for the copy): the trigger fills the rows of the setup, and nothing is left to copy. The agent switched the trigger off in the setup.
- **`OUTPUT` without `INTO`** in a statement of the application fails on a table with an enabled trigger (Msg 334). EF Core writes such statements unless it knows of the trigger. From the agent, not verified.
- **`alter column ... not null` in the breaking script** scans the table under a lock, while the new application works.

## Fix
- [ ] An example in 18.5 for a renamed column, for both servers: the migration with the trigger in both directions, the copy in a version of its own, the two migration tests, the breaking script. Verified on both servers
- [ ] One line for each point above that the example does not show

The project of the agent is a start, but was not reviewed line by line.

## Docs to update
- `docs/llms/migrations.txt` §18.5: the file has 27 600 of 39 000 characters
- `docs/deployment/zero-downtime.md`, if the example fits there

## Done when
- [ ] The example runs on SQL Server and PostgreSQL, with its migration tests
- [ ] The docs have the points above
