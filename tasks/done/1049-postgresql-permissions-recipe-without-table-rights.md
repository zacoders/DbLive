---
type: docs
priority: medium
created: 2027-01-01
closed: 2027-01-01
---
# Docs: with the "Permissions" recipe a PostgreSQL application cannot read its tables

## Release note
None. Docs and a demo project only.

## Problem
Found by the code review of 2027-01-01 before the release of 3.0.0.

The recipe gives the role of the application `usage` on the schema and `execute` on the function, and nothing else. On SQL Server that is enough: a procedure reads the tables of its owner without a check of the caller (ownership chaining). A PostgreSQL function runs with the rights of its caller unless it is `security definer`, so the caller also needs rights on the tables.

Verified on PostgreSQL 19 with `roles.sql`, `012.sales.sql` and `get_total.sql` of the page as they are, and a table `invoice`:

```sql
set role sales_app;
select get_total(1);
-- 42501: permission denied for table invoice
```

The same with a function and a table in the schema `sales` (verified). With `security definer` the call passes (verified).

The SQL tests run as a superuser and pass, so the application is the first to fail.

## Where
- `docs/deployment/code.md:156`, the grant on the schema, and line 183, the example `get_total`
- `src/Demo/Demo.PostgreSQL.Chinook`: no role and no permissions
- `docs/llms/database.md:49`, the row "Permissions of the application on code", and line 75, the grant on one object. Line 61 calls the recipe verified on both servers: that holds for the grants, not for a call that reads a table

## Fix
The role of the application gets permissions on the tables, as is usual on PostgreSQL, and the functions stay as they are. One file, `BeforeDeploy/permissions.sql`, creates the role, grants on the tables that exist, and sets `alter default privileges` for the tables that migrations create. Demo.PostgreSQL.Chinook has the file, and the docs include it.

- [x] Which one do the docs recommend, `security definer` functions or permissions on the tables? Maintainer, 2027-01-01: permissions on the tables. Procedures as the only interface fit SQL Server; for those who develop on PostgreSQL it is not quite the right approach. `security definer` stays in the docs as a remark for access only through functions.
- [x] BeforeDeploy or AfterDeploy? Maintainer, 2027-01-01: BeforeDeploy, because of the triggers of a migration (Notes).

One test calls the code as the role, because the other tests run as a superuser and cannot find a missing permission.

## Docs to update
- `docs/deployment/code.md`, "Permissions"
- `docs/llms/database.md` §16, the table and "Permissions of the application"
- `docs/examples/index.md`, the row of Demo.PostgreSQL.Chinook
- `Development.md` and `.github/workflows/docs.yml`: the page includes scripts of the demo

## Done when
- [x] The questions above are answered
- [x] The scripts of the page, as they are, were run with DbLive on PostgreSQL: a call as the role reads the table, in `public` and in the schema `sales`
- [x] The test passes with the recipe and fails without the permissions
- [x] Another role without the grants cannot read the table through the function
- [x] Docs updated

## Notes
Verified on 2027-01-01 with DbLive, on PostgreSQL 13 and 19 where no version is given.

- **Why not AfterDeploy.** An application wrote to `invoice` all the time while a release was deployed. Its migration created a table and a trigger on `invoice` that writes to it, and a code file took 2 seconds (PostgreSQL 19):

| Permissions | Writes of the application that failed with `42501` | A migration test as the role |
| --- | --- | --- |
| AfterDeploy, `grant ... on all tables` only | 65 of 87 | fails |
| AfterDeploy, with `alter default privileges` | none | fails: it does not run AfterDeploy |
| BeforeDeploy, with `alter default privileges` | none | passes |

- With AfterDeploy no test finds that `alter default privileges` is missing, because the file runs after all migrations of a new database. With BeforeDeploy `app_can_change_quantity.sql` fails without it.
- One file, not `roles.sql` and `permissions.sql`: the files of a folder run in the order of their paths, so the permissions would come before the role.
- The file runs on every deployment. An open transaction of the application that wrote to the table does not block it (PostgreSQL 19).
- A role without the grants may execute a function in `public`, and fails at the table. With `revoke ... from public` it fails at the function, and in `sales` at the schema.
- `grant ... on all tables` fails with `42501` when a table of the schema belongs to another role. It covers views. A `serial` column also needs `usage` on its sequence, an `identity` column does not.
- `set local role` by a login that is not a superuser fails, also when that login created the role. After `grant chinook_app to current_user;` it works.
- `security definer` (PostgreSQL 19): the call passes and the role cannot read the table itself. `create or replace` without the attribute takes it away. A table function is not inlined: `select * from f() where id = 5` is a function scan, and an index scan without the attribute.

## Result
- Demo.PostgreSQL.Chinook: `BeforeDeploy/permissions.sql` with the role `chinook_app`, and the test `Tests/app_can_change_quantity.sql`, which calls a procedure that reads and writes.
- `docs/deployment/code.md`, "Permissions": one tab for each engine. The PostgreSQL tab includes the two files of the demo when the site is built. `docs/llms/database.md` has a copy of `permissions.sql`.
- The idea of a separate login for the tests: `tasks/ideas/tests-under-a-login-of-their-own.md`.
- Tests: `Demo.PostgreSQL.Chinook.Tests` passes but for `LocalDeployTests` (`LocalOnly`), which was not run. `mkdocs build --strict` and `llms-docs.cs` pass.
