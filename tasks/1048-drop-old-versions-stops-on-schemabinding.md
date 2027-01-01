---
type: docs
priority: low
created: 2027-01-01
---
# Recipe "One script for all old versions" stops when old versions depend on each other (SQL Server)

## Problem
Found by the code review of 2027-01-01 before the release of 3.0.0. The recipe is older than this branch.

The SQL Server script drops the old versions one by one, ordered by kind, schema and name. When one old version uses another of the same kind through `schemabinding`, the one with the first name goes first, and that can be the one in use.

Verified on SQL Server 2025, for views and for functions: `dbo.VTop_v1 with schemabinding` selects from `dbo.VBase_v1`, and `_v2` of both exist.

```
Msg 3729: Cannot DROP VIEW 'dbo.VBase_v1' because it is being referenced by object 'VTop_v1'.
```

The breaking phase fails there, and the breaking scripts of the migrations after it do not run. The next breaking deployment does not help: the order is the same, so it stops at the same object (follows from the script, not run). `docs/llms/code.md` says the opposite, that the next breaking deployment finishes the job.

The tests of the project cannot find it: a new database never has the `_v1` objects. It shows in production first.

## Where
- `docs/deployment/breaking-changes.md:131`, the order of the drops, and the item "Dependencies" under the script, which does not name the case
- `docs/llms/code.md:131`, the copy of the script, and line 196, "Order", which names the case for functions only

PostgreSQL does not have the problem: it drops all old views in one statement, and all old functions and procedures in another.

## Fix
One of these, in both copies of the script:

1. Repeat the drops until a pass drops nothing, and fail with the last error when something is left. It needs no knowledge of the dependencies.
2. Order the drops by `sys.sql_expression_dependencies`.

- [ ] Is a longer script worth it, or is it enough to name the limit for views and functions, with the way out: drop the dependent object in a breaking script that sorts before this one? Proposal: 1 if it stays short, otherwise only the limit.

With 1, check `TransactionWrapLevel: Deployment`: the script then runs in the deployment transaction, and an error that is caught must not end that transaction.

## Docs to update
- `docs/deployment/breaking-changes.md`, "One script for all old versions": the script and "Dependencies"
- `docs/llms/code.md` §18.6: the script, "Order" and "Idempotent"; the file is close to its limit of 30 000 characters

## Done when
- [ ] The question above is answered
- [ ] With a changed script: it drops a view that another old view uses, and a function that another old function uses, verified on SQL Server with DbLive, also with `TransactionWrapLevel: Deployment`; a second run drops nothing
- [ ] With a changed script: a drop that cannot succeed still fails the deployment with the error of the server
- [ ] The sentence that the next breaking deployment finishes the job is right
- [ ] Docs updated, the script is the same in both places
