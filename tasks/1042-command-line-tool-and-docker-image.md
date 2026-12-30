---
type: feature
priority: high
created: 2026-12-30
---
# A command-line tool in a Docker image that deploys and tests a folder of scripts

## Goal
A project without .NET deploys and tests its database with DbLive: it has a folder of scripts and runs a Docker image. No C#, no .NET SDK on the machine or in the pipeline.

Needed now: a Python application is planned whose database is to be deployed with DbLive. Before this task every project needs a deployer and a test project in C#.

From the idea of 2024-01-20, GitHub issues #35 (console app) and #36 (Docker image).

## How it is used
The scripts folder is in the repository of the application: `db/` with `Migrations`, `Code`, `Tests` and `settings.json`.

```sh
docker run --rm -v ./db:/scripts:ro -e DBLIVE_CONNECTION="..." ghcr.io/zacoders/dblive:3 test --provider postgresql
docker run --rm -v ./db:/scripts:ro -e DBLIVE_CONNECTION="..." ghcr.io/zacoders/dblive:3 deploy --provider postgresql
docker run --rm -v ./db:/scripts:ro -e DBLIVE_CONNECTION="..." ghcr.io/zacoders/dblive:3 deploy --provider postgresql --breaking
```

For a release the project builds its own image, so that every environment gets the same scripts:

```dockerfile
FROM ghcr.io/zacoders/dblive:3
COPY db/ /scripts
```

The container is not a service: it does its work and exits. In Docker Compose the application waits for it with `condition: service_completed_successfully`, in production it is a step of the pipeline or a Kubernetes Job before the application.

## Plan

### The tool
In `src/DbLive.Console`, now an empty stub (`Hello, World!`).

| Argument | Meaning |
| --- | --- |
| `deploy` | The release: `DeployParameters.Default` |
| `deploy --breaking` | The breaking phase: `DeployParameters.Breaking` |
| `deploy --create-db` | `CreateDbIfNotExists`, for local and test databases (rule 18) |
| `deploy --repair-checksums` | `RepairMigrationChecksums`, for one deployment |
| `test` | What `dotnet test` of a DbLive project does, see below |
| `--provider postgresql` or `mssql` | Required |
| `DBLIVE_CONNECTION` (environment variable) | The connection string. Not an argument: it has the password, and arguments are visible in the list of processes and in the logs of a pipeline |

The scripts are read from `/scripts` with `SetScriptsFolder`.

With `--provider postgresql` the connection string is the one of Npgsql (`Host=...;Database=...`) or a URI, the usual form in Python: `postgresql://user:password@host:5432/db?sslmode=require`. Npgsql does not read a URI (see Notes), so the tool converts it: `postgres://` too, and the form of SQLAlchemy with a driver, `postgresql+psycopg://`; percent-encoded characters in the user and the password are decoded; a parameter that the tool does not know is an error that names it, not ignored.

The assembly keeps the name `DbLive.Console`: with `dblive` the restore fails, `Ambiguous project name 'dblive'`, because NuGet compares it with `DbLive` ignoring case (verified).

Exit codes: `0` success, `1` the deployment or a test failed, `2` wrong arguments or no connection string.

### `test`
1. The SQL tests, as `[SqlFact]`: `DbLiveTestDatabase.DeployAsync`, then `RunTestAsync` for each test, the tests of the migrations included.
2. The deployment test, as `[SqlDeployFact]`: `DbLiveDeploymentTest.RunAsync`.

The server is the one of the connection string: a PostgreSQL of Docker Compose or a service of the CI job. The tool starts no containers itself, so it needs no Docker inside Docker. As with `PostgreSqlFixtureBuilder` and `MsSqlFixtureBuilder`, the database name in the string is replaced: each run creates `dblive--<guid>` databases and drops them, and the database that the string names is not touched. The login needs permission to create databases.

Output is text on the console: `PASSED` or `FAILED` with the path of each test, the reason of a failure, and the totals at the end.

### In the core
- `DbLiveSqlTests.Get` takes an assembly only. The tool needs the list of the tests of a folder.
- The fixture builders take an assembly only. `DbLiveTestDatabase` and `DbLiveDeploymentTest` need just `GetBuilderAsync`; `GetProjectAssembly` is called only by the discovery of `DbLive.xunit.v3`. So the tool can have a fixture builder of its own, on a folder.
- `PostgreSqlFixtureBuilder` adds `Include Error Detail=true` to the connection string in a private method. The tool needs the same.
- Prefer what stays internal to a new public API.

### The image
- One image with both providers. They already work in one process (`SqlServerAndPostgreSqlInOneProcessTests`).
- For `linux/amd64` and `linux/arm64`.
- The base image is `mcr.microsoft.com/dotnet/runtime:10.0-noble-chiseled-extra`, the small image that has ICU. Without ICU `Microsoft.Data.SqlClient` does not open a connection (see Notes).
- About 80 MB to download on `amd64`, 63 MB on `arm64` (see Notes).
- Not as root; `/scripts` can be mounted read-only.
- Tags: `3.1.0`, `3.1` and `3`. No `latest`: a major version has breaking changes.

### CI
- `cicd.yml` builds the image from the same Release build as the packages, on every pull request, and runs it on a demo of each provider: `test`, `deploy`, `deploy --breaking`, and a project with a failing test, which must exit with `1`.
- Only `main` pushes it to `ghcr.io`, with the version of the packages. The workflow needs `packages: write`; no new secret.
- After the first push the maintainer makes the package public on GitHub, once: a new package is private.

## Not in the first version
- A report in JSON or JUnit XML. The console and the exit code are enough for a person, a pipeline and an agent; a flag can add a file later.
- Running one test or a filter.
- A `dotnet tool` and self-contained executables.

## Open questions
- [x] A `--repair-checksums` flag (`RepairMigrationChecksums`) in the first version? Without it a team without .NET has no way to repair checksums. Maintainer, 2026-12-31: yes.
- [x] Take a URI too, `postgresql://user:password@host/db`, the usual form in Python? Maintainer, 2026-12-31: yes.

## Docs to update
- `docs/llms.txt`: "What a DbLive project has" and "Known limitations" say that there is no command-line tool; rules 12 and 18 name the C# deployer only
- `docs/llms/project.txt` §3.4 (`SetScriptsFolder`), §18.10 (pipeline), and a recipe for a project without .NET
- `docs/deployment/index.md`: the first paragraph says that DbLive has no command-line tool
- A new page under `docs/` for projects without .NET: the folder, Docker Compose, CI, production, `localhost` inside a container (`host.docker.internal`); `mkdocs.yml`, a link from `docs/index.md` and `docs/gettingstarted.md`
- `docs/versioning.md`: the policy covers the commands, the arguments, the environment variable, the exit codes and the tags of the image; the text of the output is not covered
- `Development.md`, "Releases": the image

## Done when
- [ ] `deploy`, `deploy --breaking` and `deploy --create-db` work from the image on PostgreSQL and on SQL Server
- [ ] `test` runs the SQL tests, the tests of the migrations and the deployment test on both, and leaves no database behind, also after a failure
- [ ] `deploy --repair-checksums` works from the image
- [ ] A PostgreSQL URI works, with unit tests of the conversion: the port, percent-encoded characters, `sslmode`, an unknown parameter
- [ ] The exit codes are tested, also for a failed test, a failed deployment and wrong arguments
- [ ] The password is not in the output, also when the connection fails
- [ ] CI builds and tests the image on a pull request, and pushes it for both architectures from `main`
- [ ] The Docker Compose example of the docs was run as it is written
- [ ] Docs updated

## Notes
- 2026-12-30, maintainer: do it, with this plan: `test` in the image next to `deploy`, text output, `ghcr.io`, `amd64` and `arm64`.
- Verified: `NpgsqlConnectionStringBuilder` (10.0.1) throws `ArgumentException: Format of the initialization string does not conform to specification starting at index 0.` for `postgresql://u:p@localhost:5432/db`.
- Verified: with `InvariantGlobalization=true`, `SqlConnection.Open` (Microsoft.Data.SqlClient 6.1.1) throws `NotSupportedException: Globalization Invariant Mode is not supported.`
- Verified on 2026-12-31 with a prototype of ten lines (`SetScriptsFolder` and `DeployAsync`, both providers) on `amd64`: on `10.0-noble-chiseled-extra` it deployed the scripts of `Demo.PostgreSQL.Chinook` to PostgreSQL 19 and of `DemoMSSQL` to SQL Server 2025, from a read-only mount. On `10.0-noble-chiseled`, without ICU, the deployment to SQL Server failed with the error above.
- Size, compressed: the base image is 59.5 MB on `amd64` and 55.9 MB on `arm64`, the application 20 MB and 7 MB. The difference is `libmsalruntime.so` (38 MB on disk), which `Microsoft.Data.SqlClient` brings for `amd64`, for the sign-in to Microsoft Entra ID. Without it `amd64` is about 67 MB; not verified what stops working. The full `runtime:10.0` instead of the small one adds 25 MB.
- The idea named the `test` command next to `deploy` a risk for production (rule 12). It is a small one: `test` works in new databases and does not touch the one in the connection string. No guard is planned.
- The commands, arguments and exit codes become a public interface with the first release, so the first version has few of them.
