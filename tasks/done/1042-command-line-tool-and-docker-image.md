---
type: feature
priority: high
created: 2026-12-30
closed: 2026-12-31
---
# A command-line tool in a Docker image that deploys and tests a folder of scripts

## Release note
A project without .NET can use DbLive: the Docker image `ghcr.io/zacoders/dblive` deploys and tests a folder of SQL scripts, without C# and the .NET SDK. Docs: https://zacoders.github.io/DbLive/docker/.

- `deploy` deploys the release, `deploy --breaking` its breaking phase. `--create-db` creates a local or test database, `--repair-checksums` accepts edited migrations.
- `test` runs every SQL test, the tests of the migrations included, and the deployment test, in new databases that it drops.
- SQL Server and PostgreSQL in one image, for `linux/amd64` and `linux/arm64`. The connection string is in the environment variable `DBLIVE_CONNECTION`; for PostgreSQL also as a URI, `postgresql://user:password@host:5432/db`.

Nothing to change on upgrade.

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

`--breaking` does not go together with `--create-db` or `--repair-checksums`: an error of the arguments. Both belong to the release; to allow a combination later breaks nobody, to forbid it later does.

Exit codes: `0` success, `1` the deployment or a test failed, `2` wrong arguments, no connection string or one that is not valid, no scripts in `/scripts`.

### `test`
1. The SQL tests, as `[SqlFact]`: `DbLiveTestDatabase.DeployAsync`, then `RunTestAsync` for each test, the tests of the migrations included.
2. The deployment test, as `[SqlDeployFact]`: `DbLiveDeploymentTest.RunAsync`. Not run when the deployment of step 1 failed: it would fail with the same error.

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
- The base image gets security fixes between the releases of DbLive, and the image is built only on a merge to `main`. For now the maintainer releases a patch version by hand; `Development.md` says so.

## Not in the first version
- A report in JSON or JUnit XML. The console and the exit code are enough for a person, a pipeline and an agent; a flag can add a file later.
- Running one test or a filter.
- A `dotnet tool` and self-contained executables.

## Open questions
- [x] A `--repair-checksums` flag (`RepairMigrationChecksums`) in the first version? Without it a team without .NET has no way to repair checksums. Maintainer, 2026-12-31: yes.
- [x] Take a URI too, `postgresql://user:password@host/db`, the usual form in Python? Maintainer, 2026-12-31: yes.

## Docs to update
- `docs/llms.txt`: "What a DbLive project has" and "Known limitations" say that there is no command-line tool; rules 12 and 18 name the C# deployer only
- `docs/llms/project.txt` §3.4 (`SetScriptsFolder`), §18.10 (pipeline); a new file `docs/llms/docker-image.txt`, §19, for a project without .NET
- `docs/deployment/index.md`: the first paragraph says that DbLive has no command-line tool
- A new page under `docs/` for projects without .NET: the folder, Docker Compose, CI, production, `localhost` inside a container (`host.docker.internal`); `mkdocs.yml`, a link from `docs/index.md` and `docs/gettingstarted.md`
- `docs/versioning.md`: the policy covers the commands, the arguments, the environment variable, the exit codes and the tags of the image; the text of the output is not covered
- `Development.md`, "Releases": the image

## Done when
- [x] `deploy`, `deploy --breaking` and `deploy --create-db` work from the image on PostgreSQL and on SQL Server
- [x] `test` runs the SQL tests, the tests of the migrations and the deployment test on both, and leaves no database behind, also after a failure
- [x] `deploy --repair-checksums` works from the image
- [x] A PostgreSQL URI works, with unit tests of the conversion: the port, percent-encoded characters, `sslmode`, an unknown parameter
- [x] The exit codes are tested, also for a failed test, a failed deployment and wrong arguments
- [x] The password is not in the output, also when the connection fails
- [x] CI builds and tests the image on a pull request, and pushes it for both architectures from `main` (the push itself runs for the first time on the merge)
- [x] The Docker Compose example of the docs was run as it is written
- [x] Docs updated

## Notes
- 2026-12-30, maintainer: do it, with this plan: `test` in the image next to `deploy`, text output, `ghcr.io`, `amd64` and `arm64`.
- Verified: `NpgsqlConnectionStringBuilder` (10.0.1) throws `ArgumentException: Format of the initialization string does not conform to specification starting at index 0.` for `postgresql://u:p@localhost:5432/db`.
- Verified: with `InvariantGlobalization=true`, `SqlConnection.Open` (Microsoft.Data.SqlClient 6.1.1) throws `NotSupportedException: Globalization Invariant Mode is not supported.`
- Verified on 2026-12-31 with a prototype of ten lines (`SetScriptsFolder` and `DeployAsync`, both providers) on `amd64`: on `10.0-noble-chiseled-extra` it deployed the scripts of `Demo.PostgreSQL.Chinook` to PostgreSQL 19 and of `DemoMSSQL` to SQL Server 2025, from a read-only mount. On `10.0-noble-chiseled`, without ICU, the deployment to SQL Server failed with the error above.
- Size, compressed: the base image is 59.5 MB on `amd64` and 55.9 MB on `arm64`, the application 20 MB and 7 MB. The difference is `libmsalruntime.so` (38 MB on disk), which `Microsoft.Data.SqlClient` brings for `amd64`, for the sign-in to Microsoft Entra ID. Without it `amd64` is about 67 MB; not verified what stops working. The full `runtime:10.0` instead of the small one adds 25 MB.
- The idea named the `test` command next to `deploy` a risk for production (rule 12). It is a small one: `test` works in new databases and does not touch the one in the connection string. No guard is planned.
- 2026-12-31, maintainer: the deployment test is skipped after a failed deployment, `--breaking` excludes the two other flags, and a patch release by hand brings the fixes of the base image.
- 2026-12-31, maintainer: the Python project waits for the image of 3.0. No recipe for a deployer in one C# file in between.
- Arguments: `System.CommandLine` 2.0 instead of `PowerArgs`, which the stub referenced and nothing used. It gives `--help` and the errors, and lets the tool choose the exit code.
- Verified: Npgsql 10 tries the encryption of Kerberos first, and the image has no `libgssapi_krb5.so.2`, so .NET wrote `Cannot load library libgssapi_krb5.so.2` to the console on every run on PostgreSQL, successful ones too. The tool sets `GSS Encryption Mode=Disable` unless the connection string sets the option. The full `runtime:10.0` was not tried: it is 25 MB larger. `image-tests.cs` fails on this message.
- Verified: `Integrated Security=True` on SQL Server fails for the same reason, `The type initializer for 'NetSecurityNative' threw an exception.` A limitation, in the docs.
- Verified: `docker run -v` creates an empty folder for a path that does not exist and mounts it. A typo in the path would be a successful deployment of nothing and a test run without tests, so an empty `/scripts` is an error, as an assembly without scripts is for `SetProject`.
- The errors of the ADO.NET providers show the name of an unknown key, and the rest of a password with `;` that is not in quotes becomes one: `Couldn't set cd;port (Parameter 'cd;port')` for `Password=ab;cd;Port=5432` (verified). So the tool writes an error of its own for a connection string that is not valid, without any part of it. The same for a URI whose password has `/`, `?` or `#` that is not percent-encoded.
- Three errors of DbLive name its C# API (`DeployParameters.CreateDbIfNotExists`). The tool adds the command: `deploy --create-db`.
- Verified on 2026-12-31: the image for `arm64` runs `test` on PostgreSQL (under emulation). The one for `amd64` works with `--read-only --cap-drop ALL`. CI runs only `amd64`.
- `dotnet publish -r` takes `DbLive.dll` and the providers from the Release build as they are: the same SHA-256 (verified).
- The commands, arguments and exit codes become a public interface with the first release, so the first version has few of them.

## Result
- `src/DbLive.Console`: the tool, with `System.CommandLine`. `CommandLineTool` reads the arguments and checks the connection string and the scripts, `DeployCommand` and `TestCommand` run the commands, `PostgreSqlUri` converts the URI. `Dockerfile` next to it.
- No new public API. In `DbLive` an internal `DbLiveSqlTests.GetPathsAsync` lists the tests of any project; `WithErrorDetail` of `PostgreSqlFixtureBuilder` is internal now; both assemblies show their internals to `DbLive.Console`.
- More than the plan: an empty `/scripts` is an error, the Kerberos encryption of Npgsql is off, and three errors name the command of the tool (see Notes).
- Size to download: 79 MB on `amd64`, 63 MB on `arm64`.
- CI: `cicd.yml` publishes the tool from the Release build, builds the image, runs `.github/scripts/image-tests.cs` on it, builds it for both platforms, and on `main` pushes it before the packages.
- Docs: a new page `docs/docker.md` and a new file `docs/llms/docker-image.txt` (§19), with links from the pages of "Docs to update" and from `README.md`.
- Tests: `src/DbLive.Console.Tests` (the arguments, the URI, and the commands on SQL Server and PostgreSQL), 30 checks of the image in `image-tests.cs`. All tests of the solution pass. The Docker Compose example was run from the text of the page.
- Left for the release: the maintainer makes the package on GitHub public, once ("After a release" in `Development.md`). Until then `docker pull` fails for everyone else.
