# DbLive.Testcontainers.MSSQL

Runs the SQL tests of a [DbLive](https://github.com/zacoders/DbLive) project against SQL Server in Docker. `MsSqlContainerFixtureBuilder` starts one container per test process with [Testcontainers](https://dotnet.testcontainers.org/) and gives every test fixture a new database with a random name. It brings `DbLive.MSSQL` and `Testcontainers.MsSql`; Docker must be running.

With DbLive the database is developed on its own, separately from the applications, and one command, `dotnet test`, verifies every change: the deployment, the objects and the data.

```csharp
using DbLive.MSSQL;
using DbLive.xunit;
using System.Reflection;

public class MyDbTestFixture()
    : DbLiveTestFixture(new MsSqlContainerFixtureBuilder(Assembly.Load("MyDb")), dropDatabaseOnComplete: true);
```

- The image is `mcr.microsoft.com/mssql/server:2025-latest` unless you pass another one: `new MsSqlContainerFixtureBuilder(project, "mcr.microsoft.com/mssql/server:2022-latest")`.
- The fixtures of a test process share its container; the ones that start at the same time wait for its start. `dotnet test` runs each test project in a process of its own, with a container of its own. Testcontainers removes the container when the process ends, unless its resource reaper is turned off (`TESTCONTAINERS_RYUK_DISABLED=true`).
- Without Docker, use `MsSqlFixtureBuilder` from `DbLive.MSSQL` with a connection string to your server.

- Unit testing guide: https://zacoders.github.io/DbLive/unit-testing/
- Reference for AI coding agents: https://zacoders.github.io/DbLive/llms.txt
- Release notes with the upgrade steps: https://github.com/zacoders/DbLive/releases (versioning policy: https://zacoders.github.io/DbLive/versioning/)
- License: MIT, https://github.com/zacoders/DbLive/blob/main/LICENSE
