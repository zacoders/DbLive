# DbLive.xunit.v3

xUnit v3 integration for [DbLive](https://github.com/zacoders/DbLive) (`xunit.v3` 3.0.0 or later). The types are in the namespace `DbLive.xunit`:

- `[SqlFact]` turns every SQL test file of a DbLive project into its own test case in Visual Studio Test Explorer and `dotnet test`, named by its relative path; "Go to source" opens the `.sql` file. It runs the [tests of the migrations](https://zacoders.github.io/DbLive/unit-testing/migration-tests/) too, each in a new database of its own. The SQL project is the one of the class fixture: the `IClassFixture<T>` of the test class whose `T` derives from `DbLiveTestFixture`.
- `[SqlDeployFact]` deploys the whole project to an empty database the way production does (the release, the breaking phase, the breaking phase again; the SQL tests run after the first two). In the second breaking phase the breaking scripts of the Code folder, BeforeDeploy and AfterDeploy run again (the migration breaking scripts are applied by then and do not run), and the schema must not change.
- `ConnectionString` of the fixture connects C# tests to the test database: the data access code of your application against the deployed procedures, or two sessions at once.
- `LogToXUnitOutput(ITestOutputHelper)` sends DbLive logs to the test output.

With DbLive the database is developed on its own, separately from the applications, and one command, `dotnet test`, verifies every change: the deployment, the objects and the data.

The fixture gets its database from a fixture builder: `MsSqlContainerFixtureBuilder` or `PostgreSqlContainerFixtureBuilder` for a server in Docker (packages `DbLive.Testcontainers.MSSQL`, `DbLive.Testcontainers.PostgreSQL`), `MsSqlFixtureBuilder` or `PostgreSqlFixtureBuilder` for a server you run (in the provider packages). Every fixture and every test of a migration gets a new database with a random name.

```csharp
public class MyDbTestFixture()
    : DbLiveTestFixture(new MsSqlContainerFixtureBuilder(Assembly.Load("MyDb")), dropDatabaseOnComplete: true);

public class SqlTests(ITestOutputHelper output, MyDbTestFixture fixture) : IClassFixture<MyDbTestFixture>
{
    [SqlFact]
    public async Task Sql(string testFileRelativePath)
    {
        TestRunResult result = await fixture.Tester.RunTestAsync(output.WriteLine, testFileRelativePath);
        Assert.True(result.IsSuccess, result.ErrorMessage);
    }
}
```

`xunit.v3` 4.0 and later run on Microsoft.Testing.Platform v2: on the .NET 10 SDK, `dotnet test` in VSTest mode fails for such a project. Turn on the Microsoft.Testing.Platform mode of `dotnet test` in `global.json`, or reference `xunit.v3.mtp-off` instead of `xunit.v3`.

- Unit testing guide: https://zacoders.github.io/DbLive/unit-testing/
- Coming from the package `DbLive.xunit` for xUnit v2, removed in 3.0.0: https://zacoders.github.io/DbLive/unit-testing/#coming-from-dblivexunit-xunit-v2
- Reference for AI coding agents: https://zacoders.github.io/DbLive/llms.txt
- Release notes with the upgrade steps: https://github.com/zacoders/DbLive/releases (versioning policy: https://zacoders.github.io/DbLive/versioning/)
- License: MIT, https://github.com/zacoders/DbLive/blob/main/LICENSE
