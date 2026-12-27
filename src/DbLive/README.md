# DbLive

Database lifecycle management for .NET: versioned SQL migrations, re-runnable code objects (procedures, functions, views), SQL unit tests, and a separate breaking-changes phase for zero-downtime releases.

With DbLive the database is developed on its own, separately from the applications, and one command, `dotnet test`, verifies every change: the deployment, the objects and the data.

This is the core package. Install it through a database provider:

- `DbLive.MSSQL`: SQL Server and Azure SQL
- `DbLive.PostgreSQL`: PostgreSQL
- `DbLive.xunit.v3`: run SQL tests as xUnit v3 tests
- `DbLive.Testcontainers.MSSQL`, `DbLive.Testcontainers.PostgreSQL`: a test database in Docker for the SQL tests

It embeds the scripts folder that the `.csproj` names, `<DbLiveScriptsFolder>Scripts</DbLiveScriptsFolder>`, in the project's assembly, also when the project references it through these packages. A project with only SQL scripts references `DbLive` itself.

With another test framework than xUnit v3, the types of `DbLive.Testing` in this package run the SQL tests: `DbLiveTestDatabase` (a test database for a test class, with its connection string for C# tests), `DbLiveSqlTests` (the test cases) and `DbLiveDeploymentTest` (the deployment test). A ready recipe for MSTest: https://zacoders.github.io/DbLive/unit-testing/#mstest

```csharp
IDbLive deployer = new DbLiveBuilder()
    .LogToConsole()
    .SqlServer()                                  // or .PostgreSQL()
    .SetDbConnection(connectionString)
    .SetProject(Assembly.GetExecutingAssembly())  // project that embeds its Scripts folder
    .CreateDeployer();

await deployer.DeployAsync(DeployParameters.Default);
```

- Documentation: https://zacoders.github.io/DbLive/
- Reference for AI coding agents: https://zacoders.github.io/DbLive/llms.txt
- Source and demos: https://github.com/zacoders/DbLive
- Release notes with the upgrade steps: https://github.com/zacoders/DbLive/releases (versioning policy: https://zacoders.github.io/DbLive/versioning/)
- License: MIT, https://github.com/zacoders/DbLive/blob/main/LICENSE
