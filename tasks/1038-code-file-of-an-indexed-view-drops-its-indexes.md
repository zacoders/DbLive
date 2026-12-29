---
type: docs
priority: low
created: 2026-12-29
---
# Docs: the code file of an indexed view drops the indexes of the view (SQL Server)

## Problem
Found by the code review of 2026-12-29 before the release of 3.0.0.

`create or alter view` drops all indexes of the view. Verified on SQL Server 2025: a view `with schemabinding` and a unique clustered index has 1 index before `create or alter view` with the same text, and 0 after it.

`docs/existing-database.md` ("Fill the Code folder") says: one file for each view, with `create or alter` in place of `create`. The first deployment runs every file of `Code`, so an indexed view of production loses its index at once, without an error. Queries that used it get slow. The same happens later on every change of such a file.

`docs/deployment/code.md` does not mention indexed views either.

## Where
- `docs/existing-database.md:168`
- `docs/deployment/code.md`, "How it works"
- `docs/llms/code.txt` §6 and `docs/llms/project.txt` §18.2

## Fix
Say it, and what to do:

1. The view is in a migration and not in `Code`. It changes with a new migration, which builds the index too.
2. Or its code file creates the indexes after the view. The build must fit into `CodeItemTimeout`, 30 seconds by default, and runs in the transaction of the file, so readers of the view wait for it.

- [ ] Which one do the docs recommend? Proposal: the migration. An indexed view holds data, like a table, and with 2 the first deployment to production builds the index again for nothing.

## Docs to update
The four files above.

## Done when
- [ ] The question above is answered
- [ ] The recommended way was run with DbLive, also on a database that has the view already
- [ ] Docs updated
