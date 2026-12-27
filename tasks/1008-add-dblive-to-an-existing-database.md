---
type: docs
priority: medium
created: 2026-12-27
---
# Adding DbLive to an existing database: the first migration and the tests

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
2. The first migration from the schema of production. Not tried yet:
   - SQL Server: "Generate Scripts" of SSMS with "Check for object existence";
   - PostgreSQL: `pg_dump --schema-only`, which has no `if not exists` for tables, so the script needs a guard.
3. Procedures, functions and views from the schema of production, one file each, into `Code/`.
4. `dotnet test`: the project builds a new database. It fails when an object is missing, for example one of another database.
5. The simplest test for every object: it runs the procedure and ends with `select 'no-error' as assert;`. An agent can write 300 of these, and each one that fails shows a procedure that is broken or needs rows. Tests with `rows` then come with the first change of an object.
6. A deployment to a copy of production, then to production. The first deployment runs every file of `Code/`.

## Open questions
- [ ] One migration with a guard for each object, or one guard for the whole script (it runs only when a known table is missing)? The first needs a tool that writes the guards, the second does not find a table that the script has and production lacks.
- [ ] Is a check needed that the new database has the same schema as production? DbLive compares schemas in the deployment test (§13.3), but not two databases.

- [ ] Does the page also say how several services, each with migrations of its own for one database, become one DbLive project? Three of the four agents asked for it.

## Docs to update
- `docs/llms/project.txt` §18.2
- A new page under `docs/`, in the `nav` of `mkdocs.yml`, with a link from `docs/index.md` ("Where to start") and `docs/gettingstarted.md`

## Done when
- [ ] The steps were tried on both servers, on a database with tables, foreign keys and procedures that was not made by DbLive
- [ ] The page and §18.2 have the steps, and say the same
- [ ] A new agent that has only the published files adds DbLive to such a database, and the deployment to it changes no table
- [ ] `mkdocs build --strict` passes

## See also
- `done/0099-05-database-on-its-own-verified.md`: the check of the docs that found this
