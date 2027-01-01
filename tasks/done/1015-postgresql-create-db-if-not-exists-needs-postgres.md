---
type: bug
priority: low
created: 2026-12-28
closed: 2026-12-28
---
# PostgreSQL: `CreateDbIfNotExists` fails on an existing database when the role has no access to the database `postgres`

## Release note
**PostgreSQL: `CreateDbIfNotExists = true` works on an existing database without access to the database `postgres`.** DbLive now connects to the database first and to `postgres` only when the database does not exist. Before, a deployment to an existing database failed when the role had no `CONNECT` on `postgres` (`42501: permission denied for database "postgres"`), when `pg_hba.conf` did not let it in there (`28000`), and on a server without a database `postgres` (`3D000`). Nothing to change on upgrade.

## Problem
Found while working on 1014, the same problem on SQL Server.

`DeployAsync` with `CreateDbIfNotExists = true` connected to the database `postgres` first, to look for the database there. A role that can use its database and not `postgres` could not deploy, although there was nothing to create. Verified on PostgreSQL 19 and 13, the database exists in each case:

| Case | Error |
|---|---|
| `revoke connect on database postgres from public` | `42501: permission denied for database "postgres"` |
| `pg_hba.conf` lets the role into its database only | `28000: no pg_hba.conf entry for host ..., database "postgres"` |
| The server has no database `postgres` (dropped) | `3D000: database "postgres" does not exist` |

With `CreateDbIfNotExists` off each of them deploys. By default every role may connect to `postgres`, and a role without `CREATEDB` deployed to an existing database before the fix too (verified), so it is rarer than on SQL Server. Rule 18 keeps the option to local and test databases, so the priority is low.

## Where
- `src/DbLive.PostgreSQL/PostgreSqlDA.cs`, `CreateDBAsync`

## Fix
Connect to the database first, and go to `postgres` only on `3D000`, "database does not exist". The maintainer agreed, 2026-12-28.

## Docs to update
- `docs/llms/csharp-api.txt` §11.3 (the `CreateDbIfNotExists` row)
- `docs/deployment/index.md` (the table of `DeployParameters`)

## Done when
- [x] Fixed, with a test of a role without access to `postgres`
- [x] The other two cases of the table verified
- [x] Docs updated

## Notes
- PostgreSQL tells a missing database (`3D000`) from one the role may not open (`42501`), so there is nothing to ask in `postgres` after another error: it is thrown at once.
- The connection of the check is not pooled. The pool gives out a session that the drop of the database ended as an open one, and DbLive would take the dropped database for an existing one and not create it.
- A connection string without a database name still goes to `postgres` and fails there with `ArgumentNullException` ("Unquoted identifier parameter cannot be null"), as before. Connecting first would open the database named as the user, and the project would be deployed into it.
- A missing database and a role without access to `postgres`: the error of `postgres` stays, because the database has to be created from there.
- `CheckDatabaseExistsAsync` and `DropDbAsync` are not changed: the first never used `postgres`, and a database can be dropped only from another one.

## Result
- `PostgreSqlDA.CreateDBAsync` with `skipIfExists` connects to the database first (`CanOpenDatabaseAsync`, new) and returns when it opens.
- Tests: `CreateDatabaseTests` (new, 3 cases). The role without access to `postgres` failed before the fix with the `42501` of the table. Two passed before too and guard the fix: a dropped database is created again while the pool has a session of it, and a connection string without a database does not deploy to the database named as the user.
- `pg_hba.conf` and the server without a database `postgres` were checked by hand on PostgreSQL 19 and 13, before and after the fix: they need a server of their own.
- `DbLive.PostgreSQL.Tests` pass on PostgreSQL 19 with Npgsql 10 and 11. On PostgreSQL 13 five other tests fail: four use what PostgreSQL 14 brought (`idle_session_timeout`, the timeout of `pg_terminate_backend`, `begin atomic`), and `Snapshot_describes_each_kind_of_object` expects the text of a view as a newer server writes it.
