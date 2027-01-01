# Without .NET: the Docker image

An application in Python, Go, PHP or any other language deploys and tests its database with the image `ghcr.io/zacoders/dblive`. You need Docker and a folder of SQL scripts: no C# code and no .NET SDK, on your machine or in the pipeline.

The scripts are the same as in a .NET project, so the rest of this documentation applies to them: [migrations](deployment/migrations.md), [code](deployment/code.md), [SQL tests](unit-testing/index.md), [breaking changes](deployment/breaking-changes.md). Where it says `dotnet test`, you run the command `test`; where it says the deployer, you run `deploy`.

## The scripts folder

Keep the scripts in the repository of the application:

```
db/
  settings.json
  Migrations/
    001.users.sql
  Code/
    get_user.sql
    get_user.test.sql
  Tests/
```

=== "settings.json"

    ```json
    { "ProjectId": "my-app" }
    ```

=== "001.users.sql"

    ```sql
    create table users
    (
        user_id int not null primary key,
        name text not null
    );
    ```

=== "get_user.sql"

    ```sql
    create or replace function get_user(p_user_id int)
    returns table (user_id int, name text)
    language sql
    as
    $$
        select u.user_id, u.name
        from users u
        where u.user_id = p_user_id;
    $$;
    ```

=== "get_user.test.sql"

    ```sql
    -- Arrange
    insert into users (user_id, name) values (1000, 'Ann');

    -- Act: the result sets before the assert are the actual result
    select user_id, name from get_user(1000);

    -- Assert: the ones after it are the expected result
    select 'rows' as assert;
    select 1000 as user_id, 'Ann' as name;
    ```

The names of the files and folders have a meaning: see [Project Structure](project/structure.md). Set your own [`ProjectId`](features/project-id.md). The folder has nothing else at its top: a `Dockerfile` or a `README.md` goes next to `db/`, not into it.

## Docker Compose

`compose.yaml` for the development machine. The container of DbLive is not a service: it does its work and exits, and the application starts after a successful deployment.

```yaml
services:
  postgres:
    image: postgres:19
    environment:
      POSTGRES_PASSWORD: local-only
    healthcheck:
      # over TCP: while the container initializes, the server listens only on its socket
      test: ["CMD", "pg_isready", "-h", "127.0.0.1"]
      interval: 1s
      retries: 60

  db-deploy:
    image: ghcr.io/zacoders/dblive:3
    command: ["deploy", "--provider", "postgresql", "--create-db"]
    environment:
      DBLIVE_CONNECTION: postgresql://postgres:local-only@postgres:5432/app
    volumes:
      - ./db:/scripts:ro
    depends_on:
      postgres:
        condition: service_healthy

  db-test:
    image: ghcr.io/zacoders/dblive:3
    command: ["test", "--provider", "postgresql"]
    environment:
      DBLIVE_CONNECTION: postgresql://postgres:local-only@postgres:5432/app
    volumes:
      - ./db:/scripts:ro
    depends_on:
      postgres:
        condition: service_healthy
    profiles: ["test"]   # not started by "docker compose up"

  app:
    build: .
    environment:
      DATABASE_URL: postgresql://postgres:local-only@postgres:5432/app
    depends_on:
      db-deploy:
        condition: service_completed_successfully
```

```bash
docker compose up                      # deploys the database, then starts the application
docker compose run --rm db-test        # runs the tests, after every change of a script
docker compose run --rm db-deploy      # deploys the changed scripts to the local database
```

## CI

The pipeline starts a database server and runs `test`. In GitHub Actions:

```yaml
jobs:
  database:
    runs-on: ubuntu-latest
    services:
      postgres:
        image: postgres:19
        env:
          POSTGRES_PASSWORD: ci-only
        ports: ["5432:5432"]
        options: --health-cmd "pg_isready -h 127.0.0.1" --health-interval 1s --health-retries 60
    steps:
      - uses: actions/checkout@v4
      - name: Test the database
        env:
          DBLIVE_CONNECTION: postgresql://postgres:ci-only@localhost:5432/postgres
        run: docker run --rm --network host -v "$PWD/db:/scripts:ro" -e DBLIVE_CONNECTION ghcr.io/zacoders/dblive:3 test --provider postgresql
```

For SQL Server use the service `mcr.microsoft.com/mssql/server:2025-latest`, `--provider mssql` and the [connection string](#the-connection-string) of SQL Server.

## Production

Build an image of your own with the scripts in it, so that every environment gets the same ones:

```dockerfile
FROM ghcr.io/zacoders/dblive:3
COPY db/ /scripts
```

A release of the application then has these steps, all with the same image:

1. `test`, in the pipeline.
2. `deploy`, before the new version of the application starts: a step of the pipeline, or a Kubernetes Job.
3. Start the new version, stop the old one.
4. `deploy --breaking`, once the old version is gone and the release is confirmed. Skip it when the project has no [breaking scripts](deployment/breaking-changes.md).

```bash
docker run --rm -e DBLIVE_CONNECTION registry.example.com/my-app-db:1.4.0 deploy --provider postgresql
docker run --rm -e DBLIVE_CONNECTION registry.example.com/my-app-db:1.4.0 deploy --provider postgresql --breaking
```

- Create the production database yourself, before the first deployment, and leave out `--create-db`: with it a typo in the name of the database creates an empty one and deploys to it.
- Run one deployment of a database at a time. A second one fails with `DeploymentInProgressException` ([One deployment at a time](deployment/index.md#one-deployment-at-a-time)). In a Kubernetes Job set `backoffLimit: 0` and `restartPolicy: Never`: a failed deployment needs a look, not a retry.
- `-e DBLIVE_CONNECTION` without a value passes the variable of the shell on, so the password is not in the command.
- The container runs as a user without root permissions, and works with a read-only file system. That user has to read the scripts: when only their owner may, run `chmod -R o+rX ./db`, or start the container as the owner, `docker run --user "$(id -u)" ...`.

## Commands

| Command | What it does |
|---------|--------------|
| `deploy` | Deploys the release: the pending migrations, then the new and changed code. Runs no tests. |
| `deploy --create-db` | Creates the database first if it does not exist. For local and test databases. |
| `deploy --breaking` | Deploys the [breaking phase](deployment/breaking-changes.md) of the release, after `deploy` with the same scripts. |
| `deploy --repair-checksums` | Accepts applied migrations that were edited, by updating their [checksums](deployment/migrations.md#checksums). For one deployment, after you checked that the database matches the files. |
| `test` | Runs every SQL test, the [tests of the migrations](unit-testing/migration-tests.md) included, then the [deployment test](unit-testing/deployment-tests.md): the release, the breaking phase, and the breaking phase again. |

`--provider postgresql` or `--provider mssql` is required with each of them. `--breaking` does not go together with the two other options of `deploy`. `--help` lists the options.

`test` works in new databases named `dblive--<guid>` on the server of the connection string and drops them at the end, also when a test fails. It does not touch the database that the string names. The login needs permission to create databases. A run that was stopped from outside, for example a cancelled job, leaves its databases on the server.

```
Deploying the project to a new test database.
PASSED: Tests/user-name-is-required.sql
FAILED: Code/get_user.test.sql
  Data for one or more rows does not match: 1 of 1 rows.
  [Row 1] name: expected "Bob", actual "Ann"
Running the deployment test: the release, the breaking phase, the breaking phase again.
FAILED: The deployment test
  Unit test run failed. Failed test count 1 of 2: 'Code/get_user.test.sql'. Correct them first: why they failed is above.

SQL tests: 1 passed, 1 failed. The deployment test: failed.
```

| Exit code | Meaning |
|-----------|---------|
| `0` | Success |
| `1` | The deployment or a test failed |
| `2` | Nothing was done: wrong arguments, no connection string or one that is not valid, no database name in it for `deploy`, no scripts in `/scripts` or a folder there that the tool may not read |

## The connection string

The environment variable `DBLIVE_CONNECTION`. The tool never writes it to the output.

`deploy` needs the name of the database in it, `app` in the examples below. Without a name the server would choose the database, for example `master`, so `deploy` stops with exit code `2` and changes nothing. `test` needs no name.

**PostgreSQL**: a URI, or the connection string of Npgsql, the PostgreSQL driver of .NET.

```
postgresql://user:password@host:5432/app?sslmode=require
Host=host;Port=5432;Database=app;Username=user;Password=password;SSL Mode=Require
```

- `postgres://` and the form of SQLAlchemy, `postgresql+psycopg://`, work too.
- Percent-encode the characters `: / ? # [ ] @ %` in the user and the password: `p@ss` is `p%40ss`. An `@` in the rest of the URI too.
- The URI takes these parameters: `sslmode`, `sslrootcert`, `sslcert`, `sslkey`, `sslpassword`, `channel_binding`, `application_name`, `connect_timeout`, `options`. Another one is an error. For any other setting use the [connection string of Npgsql](https://www.npgsql.org/doc/connection-string-parameters.html), for example `Include Error Detail=true`, which adds the detail of the server to the errors of a deployment ([Deployment](deployment/index.md#a-deployer)).
- To check the certificate of the server, name the certificates in the URI, as for `psql`. `sslrootcert=system` takes the certificates of the image and means `sslmode=verify-full`; a weaker `sslmode` with it is an error. A file, `sslmode=verify-full&sslrootcert=/certs/ca.pem`, has to be mounted into the container; with `sslmode=require` it means `verify-ca`. Without `sslmode` a file is not used. In the connection string of Npgsql write the mode yourself, `SSL Mode=VerifyFull`: with `Require` Npgsql ignores `Root Certificate`.

**SQL Server**: `Server=host;Database=app;User ID=user;Password=password;TrustServerCertificate=True`. Leave out `TrustServerCertificate=True` when the server has a certificate of a known authority. A login with Kerberos (`Integrated Security`) does not work: the image has no Kerberos library.

**A server on your machine.** Inside a container `localhost` is the container. Use `host.docker.internal` instead; on Linux add `--add-host=host.docker.internal:host-gateway` to `docker run`.

## Versions

The image has the version of the DbLive packages. Tags: `3.1.0`, `3.1` and `3`, for `linux/amd64` and `linux/arm64`. There is no `latest`, because a new major version has [breaking changes](versioning.md). The tag `3` moves to every new release; use `3.1.0` when a build has to be the same every time.
