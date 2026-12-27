---
created: 2026-01-11
---
# SQLite provider

## Idea
A package `DbLive.SQLite` next to `DbLive.MSSQL` and `DbLive.PostgreSQL`. From GitHub issue #81, which had only a title.

## What a provider consists of
As in `src/DbLive.PostgreSQL`: `IDbLiveDA` (about 1250 lines there, 1600 for SQL Server), the schema snapshot for the deployment test, the scripts of the `dblive` tables, a fixture builder, integration tests. Then the template, a demo, and every place in the docs with a tab or a table for each engine.

## What is different in SQLite
Known from its documentation, not verified with DbLive:
- No procedures and no functions in SQL. `Code/` holds only views and triggers, so the versioned interface of procedures, the main case of DbLive, does not exist there.
- No schemas: the `dblive` tables need a prefix.
- No lock like `sp_getapplock` or an advisory lock for one deployment at a time.
- `alter table` can do little, many changes rebuild the table.
- DbLive runs scripts in a `TransactionScope`. Check first whether `Microsoft.Data.Sqlite` takes part in one.
- The tests need no Docker: the database is a file or in memory.

## Open questions
- [ ] Who needs it? An application with SQLite usually creates the database itself at its start, one for each installation.
- [x] The docs said that SQLite is planned. Keep it there? No, removed from `README.md`, `docs/features/index.md` and §19 of `docs/llms-full.txt` (maintainer, 2026-12-27): it is an idea, not a plan.
