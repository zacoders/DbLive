---
type: bug
priority: low
created: 2026-12-28
closed: 2026-12-28
---
# SQL Server: `CreateDbIfNotExists` fails on an existing database when the login has no access to `master`

## Release note
**SQL Server: `CreateDbIfNotExists = true` works on an existing database without access to `master`.** DbLive now connects to the database first and to `master` only when the database does not open. Before, a user of the database alone (a contained user, the usual one on Azure SQL) failed with `Login failed for user '...'`, and a login that does not see the database in `master` with `CREATE DATABASE permission denied in database 'master'`, although the database existed. Nothing to change on upgrade.

## Problem
Found by the first deployment to Azure SQL Database (2026-12-28).

`DeployAsync` with `CreateDbIfNotExists = true` connected to `master` first, to look for the database there. A login that can use the database and not `master` could not deploy, although there was nothing to create. Verified:

| Login | Server | Error |
|---|---|---|
| A contained user, `db_owner` of the database | Azure SQL Database, SQL Server 2025 | `Login failed for user '...'` (18456), from `master` |
| A login with `deny view any database`, `db_owner` of the database | SQL Server 2025 | `CREATE DATABASE permission denied in database 'master'` |

The error reads like a wrong password. With `CreateDbIfNotExists` off the contained user deploys. Rule 18 keeps the option to local and test databases, so the priority is low.

## Where
- `src/DbLive.MSSQL/MsSqlDA.cs`, `CreateDBAsync`, `CheckDatabaseExistsAsync`

## Fix
Connect to the database first, as `CheckDatabaseExistsAsync` does (0096-35), and go to `master` only on error 4060, "Cannot open database". The maintainer agreed, 2026-12-28.

## Docs to update
- `docs/llms/csharp-api.txt` §11.3 (the `CreateDbIfNotExists` row)
- `docs/llms/database.txt` §15 (permissions of the deployment login)
- `docs/llms/exceptions.txt` §17.1 (error 4060: a contained user gets 18456)
- `docs/deployment/index.md` (the table of `DeployParameters`)

## Done when
- [x] Fixed, with tests of both logins
- [x] Verified on Azure SQL Database
- [x] Docs updated

## Notes
- Any error but 4060 is left to the next connection, the one of the deployment lock. It fails with the same error, or succeeds after the retries of the connection string (a database on Azure SQL coming online).
- A connection string without a database name still goes to `master` and fails there. Connecting first would open the default database of the login, usually `master`, and the project would be deployed into it.
- A contained user and a wrong database name: Azure SQL gives 18456 for it, not 4060 (verified), with the option on or off. DbLive cannot tell that the database does not exist, so there is no `DatabaseNotFoundException`.
- The connection of the check is not pooled any more, also in `CheckDatabaseExistsAsync`: the pool would keep a session in the database, and repeat a failure for some seconds while another deployment creates the database.
- PostgreSQL is not changed: its roles belong to the server, so there are no users of one database. A role that may not connect to the database `postgres` has the same problem (read in the code, not run).
- What else ran on Azure SQL Database the same day, through DbLive: DemoMSSQL and AdventureWorks, each on an empty database: the release, the SQL tests (14 and 26, all passed), the breaking phase, the SQL tests again, the breaking phase and the release once more. The deployment lock, the ProjectId check and the query of Section 12.1 that finds the session of the lock work there. Not run: whatever creates or drops a database (`[SqlFact]` with its fixture, the tests of migrations, `DropDbAsync`), because the login could not.

## Result
- `MsSqlDA.CreateDBAsync` with `skipIfExists` connects to the database first and returns when it opens. `CheckDatabaseExistsAsync` uses the same private `GetCannotOpenDatabaseErrorAsync`. The queries of `master` there stay without connection retries.
- Tests: `CreateDatabaseTests` (new, 3 cases): a contained user and a login that does not see the database both deploy with `CreateDbIfNotExists`; both failed before the fix, with the errors of the table above. The third case, a connection string without a database, passed before too: it keeps the project out of `master`.
- Azure SQL Database, with the contained user that failed before: `CreateDbIfNotExists = true` deploys AdventureWorks.
