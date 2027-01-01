---
created: 2027-01-01
---
# A login of its own for the SQL tests, not a superuser

## Idea
The SQL tests run with the login of the test server. In the containers of `DbLive.Testcontainers.*` that is `postgres` on PostgreSQL and `sa` on SQL Server, and both may do everything. So no test fails on a missing permission, and the application is the first to fail. DbLive could run the tests as a special user.

Maintainer, 2027-01-01 (chat, while closing 1049): or maybe it is not needed, because there are workarounds.

It started with `tasks/done/1049-postgresql-permissions-recipe-without-table-rights.md`: with the recipe of the docs the application could not read its tables, and every test passed.

## What works today, in plain SQL
A test takes the permissions of the application for its act only, and the arrange and the assert keep those of the test login:

- PostgreSQL: `set local role chinook_app;` before the act, `reset role;` after it when the assert needs more. Example: `Tests/app_can_change_quantity.sql` in Demo.PostgreSQL.Chinook.
- SQL Server: `execute as user = 'TestApplication';` and `revert;`. Example: `Migrations/007.execute-permission-is-enough.test.sql` in DemoMSSQL.

The author has to think of it. A project with 100 tests and one such test checks the permissions of one procedure.

## Two different things
1. **The tests run as the application.** Finds a missing permission in every test. But most tests insert rows in the arrange and read tables in the assert, and the application may not be allowed to: on SQL Server it often may only execute procedures. So DbLive would have to know which part of a test is the act.
2. **The test deployment and the tests run with the permissions of the deployment login in production**, for example `db_ddladmin` and `createrole`. Finds a migration that needs more than production allows. It does not find a missing permission of the application. `PostgreSqlFixtureBuilder` and `MsSqlFixtureBuilder` take any connection string, so a project can try it today; the login must be allowed to create databases.

## Open questions
- [ ] Is it needed at all, or is a recipe with the workarounds enough?
- [ ] If it is: which of the two?
- [ ] For 1: a setting with the name of the role for all tests, or a line in the test? How does DbLive run the arrange and the assert then?
- [ ] One test that checks all permissions at once (`has_table_privilege` for every table on PostgreSQL) instead of a feature?
