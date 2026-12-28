---
type: bug
priority: low
created: 2026-12-28
closed: 2026-12-28
---
# SQL Server: `CreateDbIfNotExists` does not create the database when the first connection fails with another error

## Release note
None. The connection to the database before `master` came with 1014, which is not released yet.

## Problem
Found by the code review of 2026-12-28, in the change of 1014. Verified on SQL Server 2022 and 2025, with a TCP proxy that drops the first connection.

With `CreateDbIfNotExists = true` DbLive connects to the database first, and goes to `master` only when that fails with error 4060. After any other error it takes the database for an existing one. When the database does not exist and this one connection fails for a moment (a timeout, a dropped connection, a server that is still starting), then:

1. `GetCannotOpenDatabaseErrorAsync` returns null, the same as after a connection that opened.
2. `CreateDBAsync` returns without creating the database.
3. The connection of the deployment lock fails with `Cannot open database "..." requested by the login. The login failed.` (4060).

So the option that creates a missing database fails with the error of a missing database, and the first error, the real cause, is not shown. Before 1014 the first connection went to `master`. A dropped connection or a timeout failed that deployment too, but with its own error: SqlClient does not retry them when it opens a connection (verified, SqlClient 6.1.8).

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
- [x] A missing database is created when the first connection fails with an error other than 4060; an integration test, for example through a local TCP proxy that drops the first connection
- [x] An existing database deploys in the same case for a login without access to `master`
- [x] An error that stays is thrown itself, not 4060
- [x] `CheckDatabaseExistsAsync` gives `DatabaseNotFoundException` in the same case, or `## Notes` says why not

## Notes
- 1014 is not released yet (the last release is 2.0.0). When this is fixed before the release, the release note is `None.`, and the note of 1014 stays correct.
- The maintainer agreed to the fix, 2026-12-28.
- It is rare: the failure has to hit the first connection and spare the next one. Deployments in a loop against a starting container (SQL Server 2022, 116 attempts) gave no 4060, only the errors of the server that was starting, until one created the database.
- When the first connection fails and the database is missing, the second connection takes 10 seconds more: SqlClient retries 4060 (`ConnectRetryInterval`). It is not a new wait: before the fix the connection of the deployment lock waited as long, and then failed. Without a failure nothing changes.
- An error that stays costs no more connections than before: the second one throws it, instead of the connection of the deployment lock.
- The docs need no change: `docs/llms/csharp-api.txt` §11.3 already says that DbLive goes to `master` only after error 4060.

## Result
- `MsSqlDA.GetCannotOpenDatabaseErrorAsync` returns null only when the connection opened. After an error other than 4060 it connects once more, with the `ConnectRetryCount` of the connection string, and throws the error of that connection. `CreateDBAsync` and `CheckDatabaseExistsAsync` both use it and are not changed.
- Tests, through `DroppingProxy` (new), a TCP proxy that drops the first connections:
  - `CreateDatabaseTests`: a missing database is created; a contained user deploys to an existing database; an error that stays is thrown, not 4060.
  - `MissingDatabaseTests`: `DatabaseNotFoundException` with the option off.
  - The first and the last failed before the fix with 4060. The other two passed before too: they guard against going to `master` after any error, and against hiding the error.
- `DbLive.Tests` and `DbLive.MSSQL.Tests` pass.
