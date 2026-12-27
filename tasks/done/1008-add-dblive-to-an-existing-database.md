---
type: docs
priority: medium
created: 2026-12-27
closed: 2026-12-27
---
# Adding DbLive to an existing database: the first migration and the tests

## Release note
**Docs: how to add DbLive to an existing database.** A new page, [Add DbLive to an Existing Database](https://zacoders.github.io/DbLive/existing-database/), turns the schema of a production database into a project: how to export it, what goes into the first migration and what into `Code/`, how to compare a new database with production, and how to begin with the tests. Several services with migrations of their own for one database become one project. For AI agents it is Section 18.2 of the reference. DbLive itself did not change.

## Problem
Found while working on 0099-05.

A team with a production database, 300 procedures and no tests can use DbLive, but the docs do not say how to get there:

- **The docs for people have nothing about it** (verified 2026-12-27 by a search in `docs/` and `README.md`). The recipe is only in the reference for AI agents, `docs/llms/project.txt` §18.2.
- **How to get the first migration.** §18.2 says that it creates every object with `if not exists`, so that it changes nothing in the existing database and builds a new one. It does not say how to get such a script from the schema of a database with hundreds of tables.
- **How to begin with the tests.** Rule 23 wants a test for every code object. For 300 procedures without tests nothing says what to do first. The rule can be read in two ways: its first sentence says every object, the next one each object that you create or change.

All four agents that had only the published docs named the tests as missing, and two of them the way to the first migration (Notes of 0099-05).

## Fix
A page for people and a longer §18.2, with the same steps:

1. The project from the template, with a `ProjectId`.
2. The first migration from the schema of production: everything that is not code, each object with a guard. It is made once.
   - SQL Server: the files of a SQL project, or the same files from `sqlpackage /Action:Extract /p:ExtractTarget=SchemaObjectType`, one per object. The order: schemas, types and sequences, functions that tables use, tables, and all foreign keys at the very end, so that the order of the tables does not matter and a cycle is no problem.
   - A table: `if object_id('dbo.Users') is null begin create table ...; create index ...; end`, one guard for the table with its defaults, checks and indexes.
   - A function that a table uses (a check, a default, a computed column) is a part of the table, not code: `if object_id(...) is null exec('create function ...')`.
   - PostgreSQL: `pg_dump --schema-only`, without the lines `\restrict` and `\unrestrict`. The same guards, in `do` blocks.
3. The other procedures, functions, views and triggers from the schema of production, one file each, into `Code/`, as `create or alter` (`create or replace` on PostgreSQL).
4. `dotnet test`: the project builds a new database. It fails when a table or a function that a table uses is missing. It does not find a procedure that reads a missing table or one of another database: the tests of step 6 do.
5. Compare the schema of the new database with the one of production, with a script or a ready tool, for example a diff of two exports (`sqlpackage`, `pg_dump`). A guard skips a table that exists, so a column that differs is found only here.
6. The simplest test for every object: it runs the procedure and ends with `select 'no-error' as assert;`. An agent can write 300 of these, and each one that fails shows a procedure that is broken or needs rows. Tests with `rows` then come with the first change of an object.
7. A deployment to a copy of production, then to production. The first deployment runs every file of `Code/`.

A short section of the page and of §18.2: **several services with migrations of their own for one database** become one DbLive project.

- One first migration for each service: `001.orders.sql`, `002.billing.sql`. A foreign key to a table of another service goes into the last one, when all tables exist.
- One folder in `Code/` for each service: `Code/orders/`, `Code/billing/`.
- The services stop running migrations of their own.
- Why not a project for each service: they share one database, so they depend on each other in any case. One project, one database is the goal. DbLive also stops a second project in the same database (§14).

## Open questions
- [x] One migration with a guard for each object, or one guard for the whole script (it runs only when a known table is missing)? **A guard for each object** (maintainer, 2026-12-27, see Notes).
- [x] Is a check needed that the new database has the same schema as production? DbLive compares schemas in the deployment test (§13.3), but not two databases. **Yes, as a step of the page, without a new API** (maintainer, 2026-12-27, see Notes).
- [x] Does the page also say how several services, each with migrations of its own for one database, become one DbLive project? Three of the four agents asked for it. **Yes, a short section** (maintainer, 2026-12-27, see Notes).

## Docs to update
- `docs/llms/project.txt` §18.2, `docs/llms.txt` rule 23, `docs/llms/code.txt` §6 and `docs/deployment/code.md` (a function that a table uses)
- `docs/llms/project.txt` §2, §3: shorter, to stay under 30,000 characters; what DbLive 1.x did with a file that is not UTF-8 moves to `docs/llms/files-and-settings.txt` §4
- A new page under `docs/`, in the `nav` of `mkdocs.yml`, with a link from `docs/index.md` ("Where to start") and `docs/gettingstarted.md`

## Done when
- [x] The steps were tried on both servers, on a database with tables, foreign keys and procedures that was not made by DbLive
- [x] The page and §18.2 have the steps, and say the same
- [x] A new agent that has only the published files adds DbLive to such a database, and the deployment to it changes no table
- [x] `mkdocs build --strict` passes

## Notes
- 2026-12-27, maintainer: tables get `if object_id(...) is null create table`, procedures and functions `create or alter`. The source is a SQL project or an export of the schema: code goes to `Code/`, the rest to the migration. This is done once, so DbLive needs no tool for it.
- 2026-12-27, maintainer: a function that a table uses is not code. It cannot be changed without changing the table, so it belongs to the migrations, by design. The docs did not say it (searched in `docs/`); now `docs/deployment/code.md` and §6 do.
- 2026-12-27, maintainer: foreign keys that form a cycle are created at the very end.
- 2026-12-27, maintainer: the page says to compare the two schemas, not how in detail. An agent writes a script for it or takes a ready tool, so DbLive needs no public API.
- 2026-12-27, maintainer: several services with one database get one migration each and a folder each in `Code/`. Several projects deployed to one database are not a good idea, because they depend on each other in any case: one project, one database is what to aim for.
- 2026-12-27, verified on SQL Server 2025 with a small database not made by DbLive (two tables with foreign keys in a cycle, a schema, a sequence, a table type, a function in a check, a view, a procedure, a function, a trigger), exported with `sqlpackage` 170.6.60 and turned into a migration and code files by a script:
  - the deployment to it changed nothing in its schema, and a new database got the same schema (compared with `SchemaDiff`, which is internal: a user cannot call it);
  - the same project on a second old database, where the unnamed default has another automatic name, changed nothing either.
- 2026-12-27, verified: a guard for each constraint, as SMO writes it with `IncludeIfNotExists`, fails on that second database with `Column already has a DEFAULT bound to it.` It looks for `DF__Users__Name__4E88ABD4`, and the name differs in every database. So the guard is on the table. "Generate Scripts" of SSMS probably writes the same, not tried.
- A foreign key without a name of its own has the same problem: its guard cannot look for the name. It looks for the column in `sys.foreign_key_columns` (verified).
- 2026-12-27, verified: `create or alter function` of a function that a check uses fails with `Cannot ALTER 'dbo.IsValidPhone' because it is being referenced by object 'CK_Phone'.`
- 2026-12-27, verified: a procedure that reads `OtherDb.dbo.Missing` is deployed to a new database without an error.
- 2026-12-27, verified on PostgreSQL 19: the output of `pg_dump` as it is fails with `42601: syntax error at or near "\"`, at `\restrict`. Without these lines, with one guard for the whole script, the old database did not change and a new one got the same schema.
- 2026-12-27, verified on both servers with three schemas, one migration for each ("service"), all foreign keys at the end of the last one, one of them unnamed, and a cycle: the old database did not change, a new one got the same schema. On SQL Server also a second old database with other automatic names. The permissions of a procedure stay after `create or alter` and `create or replace`.
- 2026-12-27, verified, the diff of two exports: `sqlpackage` does not write automatic names, and `diff -r -b -i` of the old and the new database is empty. `pg_dump` writes the objects of the two databases in another order, so the lines are sorted first; then only the body that was rewritten from `begin atomic` is left.
- 2026-12-27, verified: a view and a table-valued function that read a table of a missing database are not created (`Invalid object name`), so a new database cannot be built without that database. A scalar function and a procedure are created.
- 2026-12-27, verified: the SQL of the page was run as it is, on both servers, on a new database and on one that has these tables.
- 2026-12-27, maintainer: when `project.txt` got too long, first cut what the file has too much of, not the new text. Removed: how DbLive is built inside, repeats of §11.1 and §13.2, details of old versions. 29,925 characters became 26,536.
- 2026-12-27: the check with two new agents (Sonnet), one for each server. Each had a copy of the docs, the packages of this branch and a database it did not know: 7 tables, 10 or 11 code objects, a cycle of foreign keys, functions that tables use, the history table of another tool, one procedure broken on purpose.
  - Both deployed to the old database, and no table of it changed. Checked against a state saved before the run: on PostgreSQL `xmin` and `relfilenode` of every table, index and sequence, on SQL Server `modify_date`, where only the table with a trigger differs, because its trigger is in `Code/`.
  - In both the tests passed, except the one of the broken procedure, which also fails the deployment test.
  - Both missed: what to do with an object that is broken in production, how to deploy to an empty local database, how to check that no table changed. One each: `-x Security` in the `diff` hid the schemas, how to find the functions that tables use, where a sequence and a comment go, the form of the simplest test for PostgreSQL and a trigger. The page and §18.2 say it now; the check was not repeated after that.

## See also
- `done/0099-05-database-on-its-own-verified.md`: the check of the docs that found this

## Result
Docs only, no change in DbLive.
- A new page, `docs/existing-database.md`, and §18.2 with the same steps, tried on SQL Server 2025 and PostgreSQL 19.
- Decisions of the maintainer (2026-12-27, see Notes): a guard for each table, foreign keys at the end, functions that tables use belong to the migration, the comparison of the schemas without a new API, one project for several services.
- The rule about functions that tables use is also in `docs/deployment/code.md` and §6. Rule 23 points to §18.2.
- `docs/llms/project.txt` is shorter, although §18.2 grew.
- Two new agents with only the docs added DbLive to a database they did not know, one on each server.
