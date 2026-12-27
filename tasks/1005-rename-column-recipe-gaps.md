---
type: docs
priority: medium
created: 2026-12-27
---
# The recipe for renaming a column leaves out what a real column needs

## Problem
Found while working on 1004.

A new agent renamed `Users.Name` to `FullName` on SQL Server without downtime, from the reference alone. It succeeded, but had to work these out by itself, because Section 18.5 did not have them. Checked on 2026-12-27 on SQL Server 2025 and PostgreSQL 19:

- **No example of a sync trigger.** The section named a file of DemoMSSQL, which an agent with only the reference does not have. `docs/deployment/zero-downtime.md` has a trigger, for a column that moves to another table, in one direction.
- **`OUTPUT` without `INTO`** in a statement of the application fails on a table with an enabled trigger (Msg 334, verified). It is the most serious point: the migration that creates the trigger breaks the application that is already running. EF Core writes such statements unless it knows of the trigger (verified with EF Core 10: it fails without `HasTrigger` and works with it).
- **The old column is `not null`.** The new application inserts rows without it, and on SQL Server the insert fails before an `after` trigger runs (Msg 515, verified). Not on PostgreSQL, where a `before` trigger fills the column first (verified).
- **The breaking script has to be in the version of the copy.** With the copy in a version of its own, v+1, and the drop in `<v>.breaking.sql`, as the section said, the migration tests of v+1 fail: they run after the breaking scripts of the earlier versions (verified). The agent did not report this point.
- **A large table.** The section put the column and the copy of the rows into one migration. Section 18.7 has the copy in batches, in a version of its own, and 18.5 did not refer to it.
- **A migration test of the copy, when the trigger is there already** (a version of its own for the copy): the trigger fills the rows of the setup, and nothing is left to copy. The test then passes without any copy (verified).
- **`alter column ... not null` in the breaking script** reads the table under a lock, while the new application works. On 2 million rows: 5.4 s on SQL Server, 0.2 s on PostgreSQL (verified).

Not a problem: the agent dropped the check constraint of the old column around `alter column`. SQL Server needs that only when the type changes (Msg 5074), not to change `not null` to `null` or back (verified).

## Fix
- [x] An example in 18.5 for a renamed column on SQL Server: the migration with the trigger in both directions, the copy in a version of its own, the two migration tests, the breaking script
- [ ] The same example for PostgreSQL. 18.5 has only a paragraph on what differs; its facts were checked with `psql`, not with DbLive
- [x] The points above in 18.5
- [ ] `docs/deployment/zero-downtime.md`: the point about `OUTPUT`. The page also has the copy in version 008 and the drop in the breaking script of "their migration", 007: it must be `008.breaking.sql`, see Problem

## Docs to update
- `docs/llms/rename-column.txt` §18.5 (new, moved from `docs/llms/migrations.txt`), `docs/llms.txt`
- `docs/deployment/zero-downtime.md`

## Done when
- [x] The example runs on SQL Server, with its migration tests
- [ ] The example runs on PostgreSQL, with its migration tests
- [ ] The docs have the points above

## Notes
- 2026-12-27, maintainer: the example for SQL Server first. No check constraints for an empty string in it. The trigger does not write `FullName` when the new application wrote it.
- 2026-12-27, maintainer: Section 18.5 goes to a file of its own, `docs/llms/rename-column.txt`. The example is 6 KB, and `migrations.txt` is opened for every migration.
- 2026-12-27: the example is simpler than what the agent wrote. A temporary default on the old column instead of making it nullable with a check that one of the two has a value; `check ( FullName is not null )` instead of `alter column` (0.3 s against 5.4 s on 2 million rows).
- 2026-12-27, dead end: a trigger with only `set Name = coalesce(i.FullName, i.Name)` in the branch of `update(FullName)`. `update()` is true for every insert, so a row that the old application inserts keeps `FullName` null, and the breaking script fails with Msg 547 (verified). The example has a statement of its own for these rows.
- 2026-12-27: verified with DbLive of this branch, in a project outside the repository, on SQL Server 2017 and 2025: the migration tests, the deployment test, and a release over 200 000 rows while three writers used the old column (no error, no row where the columns differ, the longest write 189 ms). The copy run again after a stop halfway copies the rest. The tests fail when the copy stops after the first batch, when one direction of the trigger is missing, and when the trigger compares values instead of `update()`.
