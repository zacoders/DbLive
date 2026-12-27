---
created: 2026-01-11
---
# MySQL provider

## Idea
A package `DbLive.MySQL` next to `DbLive.MSSQL` and `DbLive.PostgreSQL`. From GitHub issue #82, which had only a title.

MySQL has procedures, functions, views and triggers, so the model of DbLive with a versioned interface fits, unlike on SQLite (`sqlite-provider.md`, which lists what a provider consists of).

## What is different in MySQL
Known from its documentation, not verified with DbLive:
- **DDL commits the transaction.** `create table` or `alter table` ends the open transaction, so a failed migration cannot be rolled back, and a deployment cannot be one transaction. DbLive runs a migration in a transaction by default and fails a script that ended it (§10 in `docs/llms/deployment.txt`). On MySQL that would be every migration with DDL, so this is the first thing to design.
- A SQL test with DDL in it is not rolled back either.
- No `create or replace` for procedures: a code file is `drop ... if exists` and `create`, and between the two the procedure does not exist for the application.
- `DELIMITER` is a command of the client, not of the server. Scripts from other tools have it.
- A schema and a database are the same thing: the `dblive` tables go into a database of their own or get a prefix.
- `get_lock` can be the lock of one deployment at a time.

## Open questions
- [ ] MariaDB too? It differs in DDL and in what `create or replace` can do.
- [ ] Is it worth it without rollback of migrations, or does it promise less than DbLive promises on the other engines?
- [x] The docs said that MySQL is planned. Keep it there? No, removed from `README.md`, `docs/features/index.md` and §19 of `docs/llms-full.txt` (maintainer, 2026-12-27): it is an idea, not a plan.
