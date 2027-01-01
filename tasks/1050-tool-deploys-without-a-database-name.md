---
type: bug
priority: low
created: 2027-01-01
---
# Command-line tool: `deploy` without a database name deploys into the default database of the server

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

- [ ] Do it at all? An operator has to make a mistake first, and DbLive has no guards against most of those. For it: the check is a few lines, the result today is a successful deployment into `master`, and the exit codes are not released yet.
- [ ] PostgreSQL: is a string without a database an error too? There the default is the database named as the user, a convention that `psql` has as well. Proposal: yes, the same rule for both providers.

Not in this task: `DeployAsync` of the library, where the application gives the connection string.

## Docs to update
- `docs/docker.md`, "The connection string" and the table of the exit codes
- `docs/llms/docker-image.md` §19.2 and the table of the exit codes

## Done when
- [ ] The questions above are answered
- [ ] `deploy` and `deploy --breaking` without a database name exit with 2 and change nothing, with a unit test for SQL Server, for the connection string of Npgsql and for the URI
- [ ] `deploy --create-db` without a name does the same, without a stack trace
- [ ] `test` without a name still works, with a test
- [ ] Docs updated
