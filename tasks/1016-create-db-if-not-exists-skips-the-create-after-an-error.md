---
type: bug
priority: low
created: 2026-12-28
---
# SQL Server: `CreateDbIfNotExists` does not create the database when the first connection fails with another error

## Problem
Found by the code review of 2026-12-28, in the change of 1014. Read in the code, not run.

With `CreateDbIfNotExists = true` DbLive connects to the database first, and goes to `master` only when that fails with error 4060. After any other error it takes the database for an existing one. When the database does not exist and this one connection fails for a moment (a timeout, a dropped connection, a server that is still starting), then:

1. `GetCannotOpenDatabaseErrorAsync` returns null, the same as after a connection that opened.
2. `CreateDBAsync` returns without creating the database.
3. The connection of the deployment lock fails with `Cannot open database "..." requested by the login. The login failed.` (4060).

So the option that creates a missing database fails with the error of a missing database, and the first error, the real cause, is not shown. The check runs with `ConnectRetryCount = 0`, so an error that SqlClient would retry is enough. Before 1014 the first connection went to `master` with the retries of the connection string.

The next deployment creates the database, and the option is for local and test databases (rule 18), so the priority is low.

## Where
- `src/DbLive.MSSQL/MsSqlDA.cs:1256`, `CreateDBAsync`: returns when the check gives null
- `src/DbLive.MSSQL/MsSqlDA.cs:1320`, `GetCannotOpenDatabaseErrorAsync`: null for "opened" and for "another error"
- `src/DbLive.MSSQL/MsSqlDA.cs:1303`, `CheckDatabaseExistsAsync`, uses the same method: with the option off, the same case gives the error 4060 instead of `DatabaseNotFoundException`. It did so before 1014 too

PostgreSQL does not have the problem: `PostgreSqlDA.CanOpenDatabaseAsync` throws any error but `3D000`.

## Fix
Return early only when the connection opened. After an error other than 4060 connect to the database once more, with the `ConnectRetryCount` of the connection string:
- it opens: the database exists, return;
- 4060: go on to `master` and create the database;
- any other error: throw it.

Two simpler ways, and why not:
- **Throw the first error**, as on PostgreSQL. The check has no retries, so a database on Azure SQL that is coming online would fail the deployment, which 1014 avoided on purpose.
- **Go on to `master` after any error.** A user of the database alone then gets `Login failed for user` (18456) from `master` after a short network error: the misleading error that 1014 removed.

## Done when
- [ ] A missing database is created when the first connection fails with an error other than 4060; an integration test, for example through a local TCP proxy that drops the first connection
- [ ] An existing database deploys in the same case for a login without access to `master`
- [ ] An error that stays is thrown itself, not 4060
- [ ] `CheckDatabaseExistsAsync` gives `DatabaseNotFoundException` in the same case, or `## Notes` says why not

## Notes
- 1014 is not released yet (the last release is 2.0.0). When this is fixed before the release, the release note is `None.`, and the note of 1014 stays correct.
- The docs need no change: `docs/llms/csharp-api.txt` §11.3 already says that DbLive goes to `master` only after error 4060.
