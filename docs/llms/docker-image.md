# DbLive: the Docker image, for a project without .NET

> One file of the DbLive reference for AI agents. Read https://zacoders.github.io/DbLive/llms.txt first: it has the hard rules ("rule 14") and says when to open which file.
> Sections by file, `https://zacoders.github.io/DbLive/llms/<file>`: `code.md` 6, 7, 18.6; `csharp-api.md` 11.1, 11.2, 11.3, 11.4, 11.5; `database.md` 15, 16; `deployment.md` 10, 12, 18.8; `docker-image.md` 19; `exceptions.md` 17.1; `files-and-settings.md` 4, 9; `migrations.md` 5, 8.6, 18.3, 18.4, 18.7, 18.9; `project.md` 2, 3, 14, 18.1, 18.2, 18.10, 18.11; `rename-column.md` 18.5; `running-tests.md` 8.2; `test-failures.md` 17.2; `test-frameworks.md` 11.6, 13, 18.12; `writing-tests.md` 8.1, 8.3, 8.4, 8.5.

## 19. Docker image `ghcr.io/zacoders/dblive`

A project in Python, Go, PHP or any other language deploys and tests its database with Docker and a folder of SQL scripts: no C#, no `.csproj`, no .NET SDK. The tool in the image has the commands `deploy` and `test`. Everything about the scripts is the same as in a .NET project: the file names (Section 4), `settings.json` (Section 9), migrations (Section 5), code (Section 6), SQL tests (Sections 8.1 to 8.6) and the hard rules, but rule 10 (there is no `.csproj`). Where the reference says `dotnet test`, run `test`; where it says the deployer and `DeployParameters`, run `deploy` with an option of the table.

The narrative with a whole example: [docker.md](https://raw.githubusercontent.com/zacoders/DbLive/main/docs/docker.md).

### 19.1 Commands

```sh
docker run --rm -v ./db:/scripts:ro -e DBLIVE_CONNECTION ghcr.io/zacoders/dblive:3 test --provider postgresql
docker run --rm -v ./db:/scripts:ro -e DBLIVE_CONNECTION ghcr.io/zacoders/dblive:3 deploy --provider postgresql
docker run --rm -v ./db:/scripts:ro -e DBLIVE_CONNECTION ghcr.io/zacoders/dblive:3 deploy --provider postgresql --breaking
```

| Command | The same in C# |
|---|---|
| `deploy` | `DeployParameters.Default`: the release |
| `deploy --breaking` | `DeployParameters.Breaking`: the breaking phase, after `deploy` with the same scripts |
| `deploy --create-db` | `CreateDbIfNotExists = true`, only for a local or a test database (rule 18) |
| `deploy --repair-checksums` | `RepairMigrationChecksums = true`, for one deployment (Section 18.9) |
| `test` | `[SqlFact]` for every SQL test, those of the migrations included, then `[SqlDeployFact]` (Sections 13.2, 13.3) |

- `--provider postgresql` or `--provider mssql` is required. `--breaking` with `--create-db` or `--repair-checksums` is an error, exit code 2.
- The scripts are in `/scripts`: `Migrations/`, `Code/`, `Tests/` and `settings.json` directly in it (rule 16: no `Dockerfile` or `README.md` there). Mounted, read-only is enough, or copied into an image of the project: `FROM ghcr.io/zacoders/dblive:3` and `COPY db/ /scripts`. For a release build such an image, and use the same one for `test`, `deploy` and `deploy --breaking`.
- No scripts in `/scripts` is an error, exit code 2: Docker mounts an empty folder for a path that does not exist, so check the path of `-v`.
- `The scripts in /scripts cannot be read: ...`, exit code 2: the user of the container has no root permissions and may not read a folder. `chmod -R o+rX ./db`, or `docker run --user "$(id -u)"`. A single file that it may not read fails the command with exit code 1: `Access to the path '...' is denied.`
- There is no option for one test, no filter and no report file. Every run of `test` runs all tests.

### 19.2 Connection string

The environment variable `DBLIVE_CONNECTION`, never an argument. The tool does not write it to the output, also not in an error.

- PostgreSQL: a URI, `postgresql://user:password@host:5432/app?sslmode=require` (`postgres://` and `postgresql+psycopg://` too), or the connection string of Npgsql. Percent-encode `: / ? # [ ] @ %` in the user and the password (`p@ss` → `p%40ss`), and an `@` in the rest of the URI, otherwise `DBLIVE_CONNECTION is not a valid URI.` The URI takes `sslmode`, `sslrootcert`, `sslcert`, `sslkey`, `sslpassword`, `channel_binding`, `application_name`, `connect_timeout`, `options`; another parameter is an error that names it. `sslrootcert` works as in libpq: `system` means `sslmode=verify-full`, and a weaker `sslmode` with it is an error, exit code 2; a file with `sslmode=require` means `verify-ca`; a file without `sslmode` is not used. The connection string of Npgsql needs `SSL Mode=VerifyCA` or `VerifyFull`: with `Require` Npgsql ignores `Root Certificate`. Other settings, such as `Include Error Detail=true`, need the connection string of Npgsql. `test` sets `Include Error Detail=true` itself.
- SQL Server: `Server=host;Database=app;User ID=user;Password=password;TrustServerCertificate=True`. `Integrated Security` does not work: the image has no Kerberos library.
- `deploy` needs the name of the database: `Database=app`, or the path of the URI, `/app`. Without it: `DBLIVE_CONNECTION does not name the database to deploy to.`, exit code 2, nothing is changed. `test` needs no name.
- `localhost` is the container itself → `Failed to connect to 127.0.0.1:5432`. A server on the machine: `host.docker.internal`, on Linux with `--add-host=host.docker.internal:host-gateway`. In Docker Compose: the name of the service.

### 19.3 What `test` does

It deploys the scripts to a new database `dblive--<guid>` on the server of the connection string and runs every SQL test, then the deployment test in another new database: the release, the breaking phase, and the breaking phase again. Each test of a migration has a database of its own. It drops them all, also after a failure, and does not touch the database that the string names, so rule 12 is kept. The login needs permission to create databases. It starts no server: use the one of Docker Compose or a service of the CI job. A run stopped from outside leaves its databases on the server.

The output has a line for each test, `PASSED: <path>` or `FAILED: <path>`, with the reason indented under it (Section 17.2), and the totals at the end: `SQL tests: 9 passed, 0 failed. The deployment test: passed.` When the first deployment fails, no test runs: `FAILED: The deployment to the test database`, with the error (Section 17.1). When the deployment test fails only with SQL tests that failed before, it names them and has no log.

### 19.4 Exit codes

| Code | Meaning |
|---|---|
| 0 | Success |
| 1 | The deployment or a test failed |
| 2 | Nothing was done: wrong arguments, no connection string or one that is not valid, no database name in it for `deploy`, no scripts or a folder of them that the tool may not read |

### 19.5 Docker Compose and the pipeline

- The container is not a service: it does its work and exits. In Docker Compose the application waits for it: `depends_on: { db-deploy: { condition: service_completed_successfully } }`, and `db-deploy` waits for the server with `condition: service_healthy`. The health check of PostgreSQL goes over TCP, `pg_isready -h 127.0.0.1`: without `-h` it succeeds while the container still initializes.
- The pipeline is the one of Section 18.10: `test`, `deploy`, the application, `deploy --breaking`. In production `deploy` is a step of the pipeline or a Kubernetes Job with `backoffLimit: 0`, never an init container of an application with several instances (rule 20).
- Tags: `3.1.0`, `3.1`, `3`, for `linux/amd64` and `linux/arm64`, with the version of the packages. No `latest`.
