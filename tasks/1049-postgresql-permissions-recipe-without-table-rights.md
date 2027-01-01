---
type: docs
priority: medium
created: 2027-01-01
---
# Docs: with the "Permissions" recipe a PostgreSQL application cannot read its tables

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
- `docs/llms/database.md:49`, the row "Permissions of the application on code", and line 75, the grant on one object. Line 61 calls the recipe verified on both servers: that holds for the grants, not for a call that reads a table

## Fix
Say that the grants of the recipe are not enough on PostgreSQL, and show one way that works:

1. The function is `security definer` with a fixed `search_path`, for example `security definer set search_path = public, pg_temp`. The application has no rights on the tables and reaches them only through the functions, as on SQL Server. The function then runs with the rights of the login that deploys, so `execute` must be taken from `public`, or the function must be in a schema that only the role can use. The page says both already.
2. The role gets grants on the tables, `grant select, insert, update, delete on all tables in schema sales to sales_app;`, and `alter default privileges` for the tables created later. The application can then also bypass the functions.

- [ ] Which one do the docs recommend? Proposal: 1 in the example, with 2 in one sentence. 1 gives the same result as the SQL Server tab. Its price: PostgreSQL does not inline a `security definer` function into the query that calls it (known from PostgreSQL, not measured here).

Add a test that runs as the role, because the other tests cannot find a missing right:

```sql
-- Tests/app-can-call-get-total.test.sql
set local role sales_app;
select get_total(1);
select 'single-row' as assert;
```

## Docs to update
- `docs/deployment/code.md`, "Permissions"
- `docs/llms/database.md` §16, the table and "Permissions of the application"

## Done when
- [ ] The question above is answered
- [ ] The scripts of the page, as they are, were run with DbLive on PostgreSQL: a call as `sales_app` reads the table, in `public` and in the schema `sales`
- [ ] The test above passes with the recipe and fails without the rights
- [ ] Another role without the grants cannot call the function
- [ ] Docs updated
