---
type: docs
priority: low
created: 2027-01-01
closed: 2027-01-01
---
# Recipe "One script for all old versions" stops when old versions depend on each other (SQL Server)

## Release note
None. Docs only.

## Problem
Found by the code review of 2027-01-01 before the release of 3.0.0. The recipe is older than this branch.

The SQL Server script drops the old versions one by one, ordered by kind, schema and name. When one old version uses another of the same kind through `schemabinding`, the one with the first name goes first, and that can be the one in use.

Verified on SQL Server 2025, for views and for functions: `dbo.VTop_v1 with schemabinding` selects from `dbo.VBase_v1`, and `_v2` of both exist.

```
Msg 3729: Cannot DROP VIEW 'dbo.VBase_v1' because it is being referenced by object 'VTop_v1'.
```

The breaking phase fails there, and the breaking scripts of the migrations after it do not run. The next breaking deployment finishes the job, as `docs/llms/code.md` says, but not with `TransactionWrapLevel: Deployment` (see Notes).

The tests of the project cannot find it: a new database never has the `_v1` objects. It shows in production first.

## Where
- `docs/deployment/breaking-changes.md:131`, the order of the drops, and the item "Dependencies" under the script, which does not name the case
- `docs/llms/code.md:131`, the copy of the script, and line 196, "Order", which names the case for functions only

PostgreSQL does not have the problem: it drops all old views in one statement, and all old functions and procedures in another.

## Fix
One of these, in both copies of the script:

1. Repeat the drops until a pass drops nothing, and fail with the last error when something is left. It needs no knowledge of the dependencies.
2. Order the drops by `sys.sql_expression_dependencies`.

- [x] Is a longer script worth it, or is it enough to name the limit for views and functions, with the way out: drop the dependent object in a breaking script that sorts before this one? Proposal: 1 if it stays short, otherwise only the limit.

  Maintainer, 2027-01-01: the script stays as it is. The docs get a simple warning: dependent objects may not be dropped, and the script fails.

## Docs to update
- `docs/deployment/breaking-changes.md`, "One script for all old versions": "Dependencies"
- `docs/llms/code.md` §18.6: "Order" and "Idempotent"

## Done when
- [x] The question above is answered
- [x] The sentence that the next breaking deployment finishes the job is right
- [x] Docs updated

## Notes
Verified on 2027-01-01 on SQL Server 2025 (LocalDB). The first two with DbLive, the rest with `sqlcmd` unless it says DbLive:
- `TransactionWrapLevel` `Migration` and `None`: the first breaking deployment fails. Error 3729 does not end the batch, so the loop goes on and drops `VTop_v1`. The second breaking deployment drops `VBase_v1`, succeeds and runs the breaking script of the migration.
- `TransactionWrapLevel: Deployment`: the error rolls everything back, and the second breaking deployment fails in the same way.
- It happens between kinds too: an old function `with schemabinding` that selects from an old view. Views are dropped first, so the view fails.

Other ways to fix the script, tried and not taken:
- Passes with `try/catch` until nothing is dropped: works, also with DbLive and `TransactionWrapLevel: Deployment`. About 15 lines more, and it fails in a transaction with `xact_abort on`, where the caught error dooms the transaction.
- The order by `sys.sql_expression_dependencies`: works as `db_owner`. For a login with `db_ddladmin`, `db_datareader` and `db_datawriter`, which the docs recommend, the view returns no rows and no error without `VIEW DEFINITION`, and the script fails as before (with DbLive too).
- The order by `create_date desc`: two objects created one after the other can have the same date, and the order is wrong when an old object was altered later to use a newer one.

## Result
Docs only, the script did not change. `docs/deployment/breaking-changes.md` and `docs/llms/code.md` §18.6 warn that old objects that use each other `with schemabinding` may not be dropped and the script fails, with the error of the server. `docs/llms/code.md` also says that the next breaking deployment does not finish the job with `TransactionWrapLevel: Deployment`. The maintainer accepted that `docs/llms/code.md` may go over its limit of 30 000 characters.
