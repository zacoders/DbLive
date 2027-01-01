---
type: docs
priority: low
created: 2026-12-29
closed: 2027-01-01
---
# Docs: the code file of an indexed view drops the indexes of the view (SQL Server)

## Release note
None. Docs and demo project only.

## Problem
Found by the code review of 2026-12-29 before the release of 3.0.0.

`create or alter view` drops all indexes of the view. Verified on SQL Server 2025: a view `with schemabinding` and a unique clustered index has 1 index before `create or alter view` with the same text, and 0 after it.

`docs/existing-database.md` ("Fill the Code folder") says: one file for each view, with `create or alter` in place of `create`. The first deployment runs every file of `Code`, so an indexed view of production loses its index at once, without an error. Queries that used it get slow. The same happens later on every change of such a file.

`docs/deployment/code.md` does not mention indexed views either.

## Where
- `docs/existing-database.md:168`
- `docs/deployment/code.md`, "How it works"
- `docs/llms/code.md` §6 and `docs/llms/project.md` §18.2

## Fix
Say it, and what to do:

1. The view is in a migration and not in `Code`. It changes with a new migration, which builds the index too.
2. Or its code file creates the indexes after the view. The build must fit into `CodeItemTimeout`, 30 seconds by default, and runs in the transaction of the file, so readers of the view wait for it.

- [x] Which one do the docs recommend? **Maintainer, 2027-01-01:** the migration, see Notes. Proposal: the migration. An indexed view holds data, like a table, and with 2 the first deployment to production builds the index again for nothing.

## Docs to update
- `docs/existing-database.md`, the table, steps 3 and 4
- `docs/deployment/code.md`, "How it works" and a new section "Indexed views"
- `docs/deployment/zero-downtime.md`, "Transactions"
- `docs/llms/database.md` §16 (the details: `code.md` has no room), `docs/llms/code.md` §6, `docs/llms/project.md` §18.2, `docs/llms/migrations.md` §18.7, `docs/llms.txt`

## Done when
- [x] The question above is answered
- [x] The recommended way was run with DbLive, also on a database that has the view already
- [x] Docs updated

## Notes
- **Maintainer, 2027-01-01:** a view can be in a migration or in `Code`. Without an index it is code. With an index it is not only code but materialized data, so it is better created in a migration. The main problem on SQL Server is that there is no online mode: the tables are locked while the index is built, so it needs downtime.
- The Problem above is narrower than it says. `sqlpackage /Action:Extract` writes `CREATE UNIQUE CLUSTERED INDEX` into the file of the view (verified, 170.6.60), so a file taken over as it is builds the index again. The index is lost only when the script that sorts the export leaves it out.
- What the build blocks, verified on SQL Server 2025 (Enterprise Developer), plain SQL, a table of 5 million rows, another session with `set lock_timeout 500` while the transaction of the build is open: an `update` and an `insert` of the table and a read of the view wait (Msg 1222), a read of the table does not.
- `online = on` for the first index of a view: Msg 1967 on that edition. It works for `drop_existing = on` of that index and for a nonclustered index after it. That does not help a change of the view, because `create or alter view` drops the indexes. Not in the docs.
- With DbLive on SQL Server 2025. "Kept" is the same `hobt_id` in `sys.partitions` before and after:

| Database | Project | Result |
| --- | --- | --- |
| new | the view in the first migration with a guard, changed by 002 | index there after both |
| has the view | the same first migration | index kept |
| has the view | `Code` file without the index | index gone, the deployment succeeds |
| has the view | `Code` file with the index | index built again |
| deployed with the `Code` file | 002 drops the view and alters a column, the `Code` file is the same | the view is gone, the deployment succeeds |

- AdventureWorks had its two indexed views in `Code`, against the new advice, so they moved to a migration.

## Result
Docs and demo, no change in DbLive:
- The docs say that an indexed view belongs to a migration of its own, that its index needs downtime, and what goes wrong in `Code`. The first migration of an existing database creates it with a guard.
- AdventureWorks: `013.indexed-views.sql` has the two views, with `create or alter`, because a database of an earlier release has them. Their files in `Code/Views` are deleted. Verified on a new database and on one deployed with the previous scripts: both have the 20 views and the 2 indexes.
- Tests: the 30 tests of AdventureWorks, `EmbeddedScriptsParityTests`, `llms-docs.cs`, `mkdocs build --strict`.
