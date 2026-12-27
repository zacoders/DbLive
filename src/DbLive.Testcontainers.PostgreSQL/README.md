# DbLive.Testcontainers.PostgreSQL

Runs the SQL tests of a [DbLive](https://github.com/zacoders/DbLive) project against PostgreSQL in Docker. `PostgreSqlContainerFixtureBuilder` starts one container per test process with [Testcontainers](https://dotnet.testcontainers.org/) and gives every test fixture a new database with a random name. It brings `DbLive.PostgreSQL` and `Testcontainers.PostgreSql`; Docker must be running.

With DbLive the database is developed on its own, separately from the applications, and one command, `dotnet test`, verifies every change: the deployment, the objects and the data.

```csharp
using DbLive.PostgreSQL;
using DbLive.xunit;
using System.Reflection;

public class MyDbTestFixture()
    : DbLiveTestFixture(new PostgreSqlContainerFixtureBuilder(Assembly.Load("MyDb")), dropDatabaseOnComplete: true);
```

- The image is `postgres:19` unless you pass another one: `new PostgreSqlContainerFixtureBuilder(project, "postgres:17")`.
- The fixtures of a test process share its container; the ones that start at the same time wait for its start. `dotnet test` runs each test project in a process of its own, with a container of its own. Testcontainers removes the container when the process ends, unless its resource reaper is turned off (`TESTCONTAINERS_RYUK_DISABLED=true`).
- Without Docker, use `PostgreSqlFixtureBuilder` from `DbLive.PostgreSQL` with a connection string to your server.

- Unit testing guide: https://zacoders.github.io/DbLive/unit-testing/
- Reference for AI coding agents: https://zacoders.github.io/DbLive/llms.txt
- Release notes with the upgrade steps: https://github.com/zacoders/DbLive/releases (versioning policy: https://zacoders.github.io/DbLive/versioning/)
- License: MIT, https://github.com/zacoders/DbLive/blob/main/LICENSE
