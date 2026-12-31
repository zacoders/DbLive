---
type: docs
priority: medium
created: 2026-12-29
closed: 2026-12-31
---
# Docs: `drop function` and `create function` in a code file reset the permissions (PostgreSQL)

## Release note
None. Docs and a demo project only.

## Problem
Found by the code review of 2026-12-29 before the release of 3.0.0. The pattern was there before this branch.

The docs show a PostgreSQL code file as `drop function if exists f(args);` and then `create function`. DbLive runs the file again on every change, and each run makes a new function with the default permissions: its grants are gone, and `PUBLIC` may execute it.

Verified on PostgreSQL 19:

```sql
revoke execute on function f(int) from public;
grant execute on function f(int) to app;
-- {postgres=X/postgres,app=X/postgres}

drop function if exists f(int);
create function f(int) ...;
-- the default: PUBLIC may execute it, app has no grant of its own
```

So a `security definer` function that was closed to other roles is open to all of them after the next change of its body, and the deployment says nothing.

The docs say when the drop is needed (another signature or return type), but the example file keeps it for good. `docs/existing-database.md` and `docs/llms/project.md` say that production keeps its permissions because `create or replace` does. That is right, and does not hold for a file with a drop.

## Where
- `docs/llms/code.md:41`, the example
- `docs/deployment/code.md:16`, `docs/llms/database.md:48`, the tables of re-runnable patterns
- `docs/existing-database.md:45`, `docs/llms/project.md:170`, the permissions
- `docs/project/structure.md:120`, the drop as a way to make a file re-runnable
- `src/Demo/Demo.PostgreSQL.Chinook/Scripts/Code/`: `get_album_summary.sql`, `get_customer_total_spent.sql`, `get_top_tracks_by_genre.sql`

## Fix
- `create or replace function` is the pattern of the example and of the demo.
- Another return type, other names of the parameters or another list of parameters is a new contract: a new name (`_v2`), and the old function is dropped in a breaking script (§18.6).
- Say what a drop does to the permissions, and how to give the application its permissions so that they also apply to a new version: once on the schema, or `revoke` and `grant` after the function in its file.

- [x] For another list of parameters `create or replace` makes a second function (an overload) and the old one stays. Is the drop then a breaking script, as for an old version of a procedure (§18.6)? Yes, and the new function takes a new name: see the decision in the notes.

## Docs to update
The files above, `docs/llms.txt` (what `database.md` is for) and `docs/deployment/index.md` (the login of the deployment).

## Done when
- [x] A function that lost and one that kept its grants are run from the files on the page
- [x] The question above is answered
- [x] Docs and the demo updated

## Notes
- SQL Server is not affected: `create or alter` keeps the permissions.
- 2026-12-31, decision of the maintainer: `create or replace` in the docs and the demo, a new contract takes a new name, a note about the permissions. No change in DbLive.
- The first plan was the drop and the create with `revoke` and `grant` in the same file for another return type. Not taken: the application that still runs calls the old contract, and a view that uses the function blocks the drop.
- Verified on PostgreSQL 19:
  - The drop fails with `2BP01` when a view uses the function. A new database has nothing to drop, so tests do not find it.
  - `create or replace` rejects another return type, other columns of `returns table` and another name of a parameter (`42P13`).
  - With `f(a int)` and `f(a int, b int default 0)` in the database `f(1)` fails with `42725`, `is not unique`. So an overload breaks the running application, and a breaking script for the old one comes too late.
  - `grant usage on schema` is enough for functions: `PUBLIC` may execute them, but a role without `usage` gets `permission denied for schema`. It holds after a drop and for a new version.
  - `grant execute on all functions in schema` applies only to the functions that exist. `alter default privileges` applies to later ones, but only to those of the same login, and `revoke ... from public` in it has no effect together with `in schema`.
- 2026-12-31, decision of the maintainer: permissions are better given in the scripts of the project than from outside. So the role is created in `BeforeDeploy`, the grant on the schema is in the migration that creates it, and only the login and its password stay outside. `docs/existing-database.md` said that roles and permissions do not belong to the project; now they come into it after the first deployment.
- Verified on PostgreSQL 19: a role belongs to the server, so two deployments of different databases can create it at the same time, and `if not exists` alone fails with `23505` on `pg_authid_rolname_index`. The script of the page handles it.
- Verified on SQL Server 2025: a deployment login with `db_ddladmin`, `db_datareader` and `db_datawriter` cannot create the role (Msg 15247); with `db_securityadmin` it can, and can grant.
- Verified on SQL Server 2025: `grant execute on schema::sales` applies to a procedure created later. A grant on `Q_v1` stays after `create or alter` and does not apply to `Q_v2`.

## Result
- The example in `docs/llms/code.md` and the three functions of the Chinook demo use `create or replace function`. The tables of re-runnable patterns no longer show the drop.
- `docs/deployment/code.md` says why a code file has no `drop function`, and has a new section "Permissions" for SQL Server and PostgreSQL: the role, the grant on the schema and the grant on one object, all in the scripts of the project. For agents the same is in `docs/llms/code.md` §6 and `docs/llms/database.md` §16.
- Run with DbLive on PostgreSQL 19, with the files from the pages: after a change of the body the functions with `create or replace` kept their grants, the same function with a drop lost them and was open to every role, and with a view on it the next deployment failed.
- The scripts of "Permissions" were run from the page with DbLive on SQL Server 2025 and PostgreSQL 19, by a login that is not an administrator: a member of the role could call the code, also a version added by the next deployment, and another user could not.
- Tests: all 16 of `Demo.PostgreSQL.Chinook.Tests` pass, without the `LocalOnly` one, which needs a local server.
