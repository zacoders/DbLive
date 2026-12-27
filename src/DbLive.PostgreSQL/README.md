# DbLive.PostgreSQL

PostgreSQL provider for [DbLive](https://github.com/zacoders/DbLive): versioned migrations, re-runnable code objects, SQL unit tests and zero-downtime breaking changes for .NET.

With DbLive the database is developed on its own, separately from the applications, and one command, `dotnet test`, verifies every change: the deployment, the objects and the data.

```csharp
using DbLive;
using DbLive.PostgreSQL;
using System.Reflection;

IDbLive deployer = new DbLiveBuilder()
    .LogToConsole()
    .PostgreSQL()
    .SetDbConnection("Host=localhost;Database=mydb;Username=postgres;Password=...;Include Error Detail=true")
    .SetProject(Assembly.GetExecutingAssembly())
    .CreateDeployer();

await deployer.DeployAsync(DeployParameters.Default);
```

Requires PostgreSQL 13 or later.

`Include Error Detail=true` puts the detail of the server into the errors, for example the objects that depend on a table that a migration drops. The detail can have values of rows: leave the option out when they must not be in the log.

Each script file is sent as one multi-statement command. `Snapshot` isolation is not supported. DbLive's own SQL scripts (the `dblive` schema) are embedded in `DbLive.PostgreSQL.dll`; nothing needs to be copied next to your deployer.

For the SQL tests, `PostgreSqlFixtureBuilder` gives every test fixture (`DbLive.xunit.v3`) a new database on your server; `DbLive.Testcontainers.PostgreSQL` runs the server in Docker instead.

- Documentation: https://zacoders.github.io/DbLive/
- Reference for AI coding agents: https://zacoders.github.io/DbLive/llms.txt
- Release notes with the upgrade steps: https://github.com/zacoders/DbLive/releases (versioning policy: https://zacoders.github.io/DbLive/versioning/)
- License: MIT, https://github.com/zacoders/DbLive/blob/main/LICENSE
