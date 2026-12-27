---
type: docs
priority: medium
created: 2026-12-27
closed: 2026-12-27
---
# The recipe for renaming a column leaves out what a real column needs

## Release note
**Docs: renaming or moving a column without downtime.** The page "Zero-Downtime Deployment" left out two things. Check them if a release of yours follows it:

- When the copy of the rows is a version of its own, drop the sync triggers and the old column in the breaking script of that version (`008.breaking.sql`), not in the one of the version that adds the triggers. Otherwise a breaking deployment between the two drops the column before its rows are copied.
- SQL Server: a statement with `OUTPUT` and without `INTO` fails on a table with a trigger (Msg 334), so the migration that adds a sync trigger can break the running application. EF Core 7 and later writes such statements unless its model has `HasTrigger`. Change the application in a release before the trigger.

The reference for AI agents has a whole example for a renamed column on SQL Server and on PostgreSQL, with the sync trigger, the copy in batches, the migration tests and the breaking script: https://zacoders.github.io/DbLive/llms/rename-column.txt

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
- [x] The same example for PostgreSQL
- [x] The points above in 18.5
- [x] `docs/deployment/zero-downtime.md`: the point about `OUTPUT`. The page also has the copy in version 008 and the drop in the breaking script of "their migration", 007: it must be `008.breaking.sql`, see Problem

## Docs to update
- `docs/llms/rename-column.txt` §18.5 (new, moved from `docs/llms/migrations.txt`), `docs/llms.txt`
- `docs/deployment/zero-downtime.md`

## Done when
- [x] The example runs on SQL Server, with its migration tests
- [x] The example runs on PostgreSQL, with its migration tests
- [x] The docs have the points above

## Notes
- 2026-12-27, maintainer: the example for SQL Server first. No check constraints for an empty string in it. The trigger does not write `FullName` when the new application wrote it.
- 2026-12-27, maintainer: Section 18.5 goes to a file of its own, `docs/llms/rename-column.txt`. The example is 6 KB, and `migrations.txt` is opened for every migration.
- 2026-12-27: the example is simpler than what the agent wrote. A temporary default on the old column instead of making it nullable with a check that one of the two has a value; `check ( FullName is not null )` instead of `alter column` (0.3 s against 5.4 s on 2 million rows).
- 2026-12-27, dead end: a trigger with only `set Name = coalesce(i.FullName, i.Name)` in the branch of `update(FullName)`. `update()` is true for every insert, so a row that the old application inserts keeps `FullName` null, and the breaking script fails with Msg 547 (verified). The example has a statement of its own for these rows.
- 2026-12-27: verified with DbLive of this branch, in a project outside the repository, on SQL Server 2017 and 2025: the migration tests, the deployment test, and a release over 200 000 rows while three writers used the old column (no error, no row where the columns differ, the longest write 189 ms). The copy run again after a stop halfway copies the rest. The tests fail when the copy stops after the first batch, when one direction of the trigger is missing, and when the trigger compares values instead of `update()`.
- 2026-12-27, mistake in the first text of 18.5 for PostgreSQL: it had `add constraint ... not valid`, `validate constraint` and `set not null` as the way for a large table, and did not say that each needs a file of its own. In one file they are one transaction, and `validate` runs under the `AccessExclusiveLock` of `add constraint` (verified with `pg_locks`). The example has plain `set not null` (0.09 s on 2 million rows here, 0.2 s in Problem), and two more versions for a table where that is too long: `set not null` takes 3 ms then (verified).
- 2026-12-27: the example for PostgreSQL verified with DbLive of this branch, in a project outside the repository, with the scripts taken from the text of `rename-column.txt`, on PostgreSQL 13 and 19, with and without the two versions for a large table:
  - the migration tests and the deployment test;
  - a release over 20 000 and 200 000 rows, with three writers of the old application during `Default`, both applications side by side after it, and three writers of the new one during `Breaking`: no error, no lost write, no row where the columns differ, the longest write 6 ms;
  - the copy run again after a stop halfway copies the rest; the breaking script fails on a row without `full_name` and drops nothing (PostgreSQL 19).
- 2026-12-27: the tests of the example fail when the copy stops after the first batch, when any of the three branches of the trigger is missing, and with `002.breaking.sql`. With the trigger on in the setup they pass without any copy, as on SQL Server (verified).
- 2026-12-27: the trigger for PostgreSQL compares values, so with `citext` or a nondeterministic collation a change of case only is lost. The cast to `text` and `collate "C"` see it (verified with `select`, not in the trigger).
- 2026-12-27: the trigger of `docs/deployment/zero-downtime.md` loses what the new application writes: 1007.

## Result
Docs only, no change in DbLive.
- Section 18.5 is a file of its own, `docs/llms/rename-column.txt`, and `docs/llms.txt` says when to open it. The steps are corrected: the copy of the rows in a version of its own, and the breaking script in the version of the copy. New are an example for SQL Server and one for PostgreSQL, each with the trigger in both directions, the copy in batches, two migration tests and the breaking script, and a list of what to keep when the example is changed.
- `docs/deployment/zero-downtime.md`: a warning about `OUTPUT` without `INTO`, and the drop in `008.breaking.sql` instead of the breaking script of 007.
- Verified with DbLive on SQL Server 2017 and 2025 and on PostgreSQL 13 and 19: the migration tests, the deployment test, and a release while applications write: the old one on SQL Server, the old and the new one on PostgreSQL. Details in Notes.
- Found on the way: 1007 (the trigger of `zero-downtime.md` loses what the new application writes).
