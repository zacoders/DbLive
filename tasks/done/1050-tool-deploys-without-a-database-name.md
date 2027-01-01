---
type: bug
priority: low
created: 2027-01-01
closed: 2027-01-01
---
# Command-line tool: `deploy` without a database name deploys into the default database of the server

## Release note
None. The command-line tool is new in this release.

## Problem
Found by the code review of 2027-01-01 before the release of 3.0.0.

The tool checks that the connection string can be parsed, not that it names a database. Without a name the server chooses one, and `deploy` puts the project there and exits with 0. Verified:

| `DBLIVE_CONNECTION` | Command | Result |
| --- | --- | --- |
| `Server=...;User ID=sa;Password=...` | `deploy --provider mssql` | exit code 0, the `dblive` tables and the tables of the project are in `master` |
| `postgresql://postgres:pw@host:5432` | `deploy --provider postgresql` | exit code 0, the same in the database `postgres` |
| `postgresql://postgres:pw@host:5432` | `deploy --provider postgresql --create-db` | a stack trace: `ArgumentNullException: Unquoted identifier parameter cannot be null` |

It needs a mistake in the secret. The tool already stops at two mistakes of this kind with exit code 2: an empty connection string, and a scripts folder without files.

## Where
- `src/DbLive.Console/CommandLineTool.cs:146`, `GetProject`: used by `deploy` and by `test`
- `src/DbLive.Console/IProvider.cs`, `MsSqlProvider.cs`, `PostgreSqlProvider.cs`: `ReadConnectionString`

`CreateDBAsync` of both providers handles the missing name for `CreateDbIfNotExists` only (`done/1014-...`, `done/1015-...`).

## Fix
`deploy` fails with a `UsageException`, exit code 2, when the connection string names no database: `Initial Catalog` of SQL Server, `Database` of Npgsql or the path of the URI. The message says where the name goes and does not show the string. `test` does not need a name, because it replaces it, so it stays as it is.

- [x] Do it at all? An operator has to make a mistake first, and DbLive has no guards against most of those. For it: the check is a few lines, the result today is a successful deployment into `master`, and the exit codes are not released yet. Maintainer, 2027-01-01: yes.
- [x] PostgreSQL: is a string without a database an error too? There the default is the database named as the user, a convention that `psql` has as well. Proposal: yes, the same rule for both providers. Maintainer, 2027-01-01: yes, for both.

Not in this task: `DeployAsync` of the library, where the application gives the connection string.

## Docs to update
- `docs/docker.md`, "The connection string" and the table of the exit codes
- `docs/llms/docker-image.md` §19.2 and the table of the exit codes

## Done when
- [x] The questions above are answered
- [x] `deploy` and `deploy --breaking` without a database name exit with 2 and change nothing, with a unit test for SQL Server, for the connection string of Npgsql and for the URI
- [x] `deploy --create-db` without a name does the same, without a stack trace
- [x] `test` without a name still works, with a test
- [x] Docs updated

## Notes
- The check runs after the one of the scripts folder. `image-tests.cs` has a string without a database, `Host=localhost`, and expects the error about the scripts.
- A PostgreSQL string without a database worked when the database has the name of the user. Now it needs the name too.
- Npgsql does not read the variable `PGDATABASE` (its name is not in the assemblies of 10.0 and 11.0), so a name can come only from the connection string.

## Result
- `IProvider.CheckDatabaseName` (new) throws a `UsageException` when `Initial Catalog` or `Database` is empty. Only `deploy` calls it, before it connects, so `--breaking` and `--create-db` are covered too. The library is not changed.
- Tests: `Deploy_without_a_database_name_exits_with_2`, 6 connection strings, each with `deploy`, `deploy --breaking` and `deploy --create-db`. Before the fix all 6 failed at the plain `deploy`, with the code 1 of a server that does not answer. `Test_needs_no_database_name` on both servers passed before too: it keeps the check out of `test`.
