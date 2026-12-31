# DbLive: SQL tests in xUnit v3, MSTest and other frameworks

> One file of the DbLive reference for AI agents. Read https://zacoders.github.io/DbLive/llms.txt first: it has the hard rules ("rule 14") and says when to open which file.
> Sections by file, `https://zacoders.github.io/DbLive/llms/<file>`: `code.md` 6, 7, 18.6; `csharp-api.md` 11.1, 11.2, 11.3, 11.4, 11.5; `database.md` 15, 16; `deployment.md` 10, 12, 18.8; `docker-image.md` 19; `exceptions.md` 17.1; `files-and-settings.md` 4, 9; `migrations.md` 5, 8.6, 18.3, 18.4, 18.7, 18.9; `project.md` 2, 3, 14, 18.1, 18.2, 18.10, 18.11; `rename-column.md` 18.5; `running-tests.md` 8.2; `test-failures.md` 17.2; `test-frameworks.md` 11.6, 13, 18.12; `writing-tests.md` 8.1, 8.3, 8.4, 8.5.

## 13. xUnit v3 integration (`DbLive.xunit.v3`)

SQL tests run like ordinary C# unit tests: the fixture builds a temporary database from the project scripts (in a Docker container or on a local server, with a random name), the tests run against it, and the database is dropped at the end. No shared test database is needed, and every developer machine and CI run starts from the same database.

`DbLive.xunit.v3` is a thin layer over the types of Section 11.6: `DbLiveTestFixture` over `DbLiveTestDatabase`, the discovery of `[SqlFact]` over `DbLiveSqlTests.Get`, `DeploymentTest` over `DbLiveDeploymentTest`, `LogToXUnitOutput` over `LogTo(Action<string>)`. Another test framework uses those types itself (Section 8.2; MSTest: the recipe of Section 18.12). A test project references xUnit v2 or v3, never both. When the solution has test projects on xUnit v2, leave them as they are and put the SQL tests into a test project of their own on xUnit v3: with `xunit.v3.mtp-off` (below) both run in one `dotnet test` (verified). A test project with the removed package `DbLive.xunit`: Section 13.4.

xUnit v3 test project packages: `xunit.v3.mtp-off` or `xunit.v3` (3.0.0 or later), `DbLive.xunit.v3`, and `DbLive.Testcontainers.MSSQL` or `DbLive.Testcontainers.PostgreSQL` (a test database in Docker; brings the provider and Testcontainers). Without Docker: the provider package instead. For Visual Studio Test Explorer and `dotnet test` in VSTest mode also `Microsoft.NET.Test.Sdk` and `xunit.runner.visualstudio`. An xUnit v3 test project is an executable (`<OutputType>Exe</OutputType>`; `Microsoft.NET.Test.Sdk` sets it too). Reference the SQL project.

- **`xunit.v3.mtp-off` or `xunit.v3`.** `xunit.v3` 4.0 and later bring Microsoft.Testing.Platform v2. On the .NET 10 SDK or later `dotnet test` in its default VSTest mode then fails with `Testing with VSTest target is no longer supported by Microsoft.Testing.Platform on .NET 10 SDK and later`. `xunit.v3.mtp-off` is the same xUnit v3 without it and works in VSTest mode; the template uses it (Section 18.1). With `xunit.v3`, opt in to the Microsoft.Testing.Platform mode of `dotnet test` in `global.json` (`{ "test": { "runner": "Microsoft.Testing.Platform" } }`); every test project of the solution must then run on Microsoft.Testing.Platform, an xUnit v2 project cannot. This is the behavior of xUnit and the .NET SDK, not of DbLive; `DbLive.xunit.v3` works in both modes.
- `dotnet new xunit` of the .NET SDK creates an xUnit v2 project (10.0 and 11.0, verified). To make it v3: `dotnet remove package xunit`, `dotnet add package xunit.v3.mtp-off`.
- An `xunit.v3` older than 3.0.0 is not blocked: the restore only warns, `NU1608: Detected package version outside of dependency constraint: xunit.v3.core 2.0.3 requires xunit.v3.extensibility.core (= 2.0.3) but version xunit.v3.extensibility.core 3.0.0 was resolved`. The project then mixes two xunit versions, and `dotnet test` with `xunit.runner.visualstudio` finds no test in it at all, also no C# test, and passes. On this warning update the `xunit.v3` package to 3.0.0 or later.

### 13.1 Fixture builder

The fixture gets its database from an `IDbLiveFixtureBuilder` (Section 11.5). Use a ready-made one; do not write a builder class unless the database needs a setup they do not cover:

```csharp
using DbLive.MSSQL;
using System.Reflection;

new MsSqlContainerFixtureBuilder(typeof(MyDbMarker).Assembly)                 // SQL Server in Docker
new MsSqlFixtureBuilder(typeof(MyDbMarker).Assembly,
    "Server=localhost;Database=master;Trusted_Connection=True;TrustServerCertificate=True;")   // a local server

// PostgreSQL (using DbLive.PostgreSQL):
new PostgreSqlContainerFixtureBuilder(typeof(MyDbMarker).Assembly)            // postgres:19 in Docker
new PostgreSqlFixtureBuilder(typeof(MyDbMarker).Assembly, "Host=localhost;Username=postgres;Password=...")
```

Every fixture gets a new database with a random name on that server, so test classes that xUnit runs in parallel never share one. A custom builder implements both members of `IDbLiveFixtureBuilder` (namespace `DbLive`): `GetBuilderAsync()` returns `new DbLiveBuilder().SqlServer().SetDbConnection(<connection string with a new database name>).SetProject(<assembly>)`, a new builder on every call (its caller disposes it, Section 11.5), `GetProjectAssembly()` returns the same assembly.

### 13.2 Every SQL test as its own xUnit test: `[SqlFact]`

```csharp
using DbLive.MSSQL;
using DbLive.Testing;
using DbLive.xunit;
using Xunit;

// Must derive from DbLiveTestFixture and have a public parameterless constructor.
public class MyDbTestFixture()
    : DbLiveTestFixture(new MsSqlContainerFixtureBuilder(typeof(MyDbMarker).Assembly), dropDatabaseOnComplete: true);

public class SqlTests(ITestOutputHelper output, MyDbTestFixture fixture)
    : IClassFixture<MyDbTestFixture>
{
    [SqlFact]
    public async Task Sql(string testFileRelativePath)
    {
        TestRunResult result = await fixture.Tester.RunTestAsync(output.WriteLine, testFileRelativePath);
        Assert.True(result.IsSuccess, result.ErrorMessage);
    }
}
```

- `[SqlFact]` takes no fixture type. Discovery takes the fixture of the test class: the `T` of its `IClassFixture<T>` (also one declared on a base class) that derives from `DbLiveTestFixture`. It creates the fixture with its public parameterless constructor and reads the SQL tests from the assembly of its fixture builder (`GetProjectAssembly()`). A fixture that the class gets from a collection fixture (`ICollectionFixture<T>`) or an assembly fixture is not found.
- Discovery creates one test case per SQL test file; the display name is the relative path and "go to source" opens the `.sql` file at `<ProjectDir>/<DbLiveScriptsFolder>/<relative path>`, from the assembly metadata (Section 3.1) of the fixture builder's `GetProjectAssembly()`; `Scripts` when `DbLiveScriptsFolder` is missing. Without the `ProjectDir` metadata the tests are still discovered and run, only "go to source" opens the test method instead of the `.sql` file. The traits, `Skip` and `Explicit` of `[SqlFact]` apply to every case.
- Discovery reads tests from the SQL project's dll (`SetProject`), so a new test file appears after a build; Test Explorer and `dotnet test` build before running.
- Run one test: `dotnet test --filter "DisplayName~get_user"` runs the SQL tests with this text in their relative path, ignoring case; `DisplayName~Code/get_user.test.sql` is one file. The fixture still deploys the whole project. The filter works in VSTest mode and on Microsoft.Testing.Platform (verified on `xunit.v3` 4.0.3). MSTest needs another property (Section 18.12).
  - A filter that matches no test is not an error in VSTest mode: `No test matches the given testcase filter`, exit code 0. Check that the output counts the test (`Passed: 1`), or add `-- RunConfiguration.TreatNoTestsAsError=true` at the end of the command, then the exit code is 1. On Microsoft.Testing.Platform it is 8.
  - Not with `--no-build` after a change of a script: the scripts are in the dll of the SQL project, so the test would run the old ones.
- The fixture deploys once per test class (migrations, code and breaking; no tests) into a fresh database, then drops it if `dropDatabaseOnComplete`. With `false` the database stays, with the deployed objects and the rows that the deployment wrote: connect to it and run the script of a test by hand. It does not show the data of a failed test, whose transaction is rolled back. It helps only on a server of your own (`MsSqlFixtureBuilder`, `PostgreSqlFixtureBuilder`): a container is removed when the test process ends.
- The tests of the migrations (`Migrations/007.phones-moved.test.sql`) are test cases too. Each deploys a new database of its own from the same fixture builder (Section 8.6); no C# changes. xUnit decides the order of all test cases, and DbLive sets none: the tests of `Migrations`, `Code` and `Tests` come mixed (verified). No test may depend on another one. `--filter "DisplayName~Migrations/007"` runs those of version 7.
- `DbLiveTestFixture.ConnectionString` is the connection string of that database, for C# tests (Section 8.2, "C# tests on the test database"): put them in a test class of their own with the same `IClassFixture<T>`, so a database of their own. Before `InitializeAsync` it throws `InvalidOperationException`, as `Tester` does.
- The drop of the fixtures (`DbLiveTestFixture`, `DeploymentTest`) ends the sessions still open in the database, also the idle connections of the pool. On SQL Server it kills them first when the login may (`VIEW SERVER STATE` and `ALTER ANY CONNECTION`, as `sa` of a container); otherwise `single_user with rollback immediate` ends them, and the drop takes about 3 seconds longer. On Azure SQL Database it runs `drop database` alone: Azure SQL Database has no `single_user`, and its drop ends the sessions itself.
- A test class without an `IClassFixture<T>` of a `DbLiveTestFixture`, with more than one, or with a fixture that is abstract or has no public parameterless constructor produces one failing test case named after the test method, with the reason and an example: `Invalid fixture for SqlFact: the test class MyTests.SqlTests has no IClassFixture<T> where T derives from DbLiveTestFixture.` The xUnit analyzer rule `xUnit1056` reports an abstract fixture and one without a public constructor at build time.
- An error of the project found while discovery reads the tests produces one failing test case named after the test method, and `dotnet test` fails: "Exception during discovery" with the exception. xUnit v3 initializes the class fixture before that case runs. When the deployment of the fixture fails with the same error (an invalid `settings.json`, `ScriptsNotEmbeddedException`, the checks of Section 4), the case reports `Class fixture type '<fixture>' threw in InitializeAsync` with that exception instead.
- `DbLiveTestFixture` implements `IAsyncLifetime` of xUnit v3: `ValueTask InitializeAsync()` and `ValueTask DisposeAsync()`. `ITestOutputHelper` is `Xunit.ITestOutputHelper`. Outside the constructor of the test class, `TestContext.Current.TestOutputHelper` gives it.
- `[SqlFact]` and `[SqlDeployFact]` get the source file and line of the test method from the compiler (`[CallerFilePath]`, `[CallerLineNumber]`, as `[Fact]` of xUnit v3 does). Never pass them.

### 13.3 Deployment test: `[SqlDeployFact]`

```csharp
using DbLive.MSSQL;
using DbLive.xunit;
using Xunit;

public class DeploymentTests(ITestOutputHelper output)
{
    /// <summary>
    /// Deploys the project to an empty database as production does, in three deployments:
    /// 1. migrations and code, then the SQL tests;
    /// 2. the breaking phase, then the SQL tests again;
    /// 3. the breaking phase once more, which must not change the schema.
    /// Then drops the database.
    /// </summary>
    [SqlDeployFact]
    public Task ReleaseDeploys() => new DeploymentTest(
        fixtureBuilder: new MsSqlContainerFixtureBuilder(typeof(MyDbMarker).Assembly),
        dropDatabaseOnComplete: true).DeployAsync(output);
}
```

`[SqlDeployFact]` is a plain xUnit fact (a `FactAttribute`); the test is one case. `DeploymentTest` (namespace `DbLive.xunit`) is not an xUnit fixture: the test creates it with `new`, and the test class implements no `IAsyncLifetime`. `DeploymentTest.DeployAsync(output)` gets a new database from the fixture builder, deploys it, drops it when `dropDatabaseOnComplete` is true (also when the deployment fails; an error of the drop goes to the test output and does not replace the error of the deployment), and disposes the builder. It deploys to the fresh database as production does, in three deployments:

1. Migrations and code (the flags of `DeployParameters.Default`, with `CreateDbIfNotExists`: the database is new), then all SQL tests (`RunAllTestsAsync`). The release is deployed, its breaking changes are not: old application instances still run.
2. `DeployParameters.Breaking`: the breaking phase, then all SQL tests again. The breaking phase guard must pass after a normal deployment. The breaking script of every migration runs once, with its own settings file.
3. `DeployParameters.Breaking` once more: every breaking script of the Code folder runs again (catches a non-idempotent one) and BeforeDeploy/AfterDeploy scripts run a third time; migration breaking scripts are already applied and do not run. The schema must not change.

A script that ends the transaction it runs in (`COMMIT`, `ROLLBACK`, `BEGIN; ... COMMIT;` on PostgreSQL) fails the deployment test on every run, with its file (Section 10). So does a script that leaves a transaction open (`BEGIN TRANSACTION` without `COMMIT`; on PostgreSQL a script without a transaction of DbLive), and a SQL Server test that does it, also in a procedure it calls (Section 8.2).

The deployment test does not run the tests of the migrations (Section 8.6): `[SqlFact]` does.

A deployment where every migration runs once, in one run with the breaking phase, followed by every SQL test on that data, is what the `[SqlFact]` fixture does (Section 13.2): keep both. Limit: on a fresh database an old version such as `_v1` never existed, so dropping an `_v1` that really exists is not tested (it needs the build of the previous release). Keep this test in CI.

Schema check. A script that runs without an error is not enough: the deployment test reads the schema from the catalog (`sys.*` views, `pg_catalog`) before and after the last deployment, `DeployParameters.Breaking` once more, in which the breaking scripts of the Code folder, BeforeDeploy and AfterDeploy run again. A difference fails the case with `SchemaChangedException` (namespace `DbLive.Testing`); its message lists the differences.

- Compared: schemas; tables (partitioning, unlogged, system versioning); columns (type with length/precision/scale, nullability, default, identity seed and increment, computed or generated expression, collation); primary keys, unique, foreign key (columns, referenced table, actions, disabled/not trusted) and check constraints, PostgreSQL exclusion constraints; indexes (key columns and their order, included columns, filter, unique, index type, disabled); views (also PostgreSQL materialized views), functions, procedures and triggers (definition text, disabled); user types (SQL Server alias and table types; PostgreSQL enums, domains, composite and range types); sequences (options); SQL Server synonyms and database DDL triggers; PostgreSQL extensions (version, schema) and event triggers.
- Not compared: DbLive's own schema `dblive`; data (a breaking script whose second run deletes more rows passes); object ids; column order; names that SQL Server generates for unnamed constraints (`DF__Person__Phone__3A81B327`): such a default belongs to its column, a primary key to its table, an unnamed unique, foreign key or check constraint is identified by its table and definition; current identity and sequence values; statistics; permissions; extended properties and comments; objects that belong to a PostgreSQL extension; physical options on SQL Server (fill factor, compression, filegroup, partition scheme). On PostgreSQL the storage parameters of an index (`with (fillfactor = 80)`) are part of its definition and compared (verified), but not those of the index of a primary key or unique constraint.
- Definitions are compared as text in the engine's own form. The text of views, functions, procedures and triggers is compared with whitespace collapsed; on SQL Server `create or alter` and `alter` count as `create` (the server stores them so). PostgreSQL names are compared as they are: the names it generates (`person_pkey`, `person_age_check`) depend only on the table and columns.
- Runs on every server version DbLive supports (Section 2). Production deployments never read the snapshot.

Failure message (one line per object; `missing`: in the earlier schema only, `extra`: in the later one only, `changed` with `was`/`now`; the objects of a missing or extra table are counted on its line):

A breaking script of the Code folder whose second run drops more than the first one, typically because it checks a condition on an object it drops itself:

```
DbLive.Testing.SchemaChangedException : Deployment test: a second breaking deployment changed the schema. The breaking scripts of the Code folder and the BeforeDeploy/AfterDeploy scripts run again on it and must not change the schema:
  missing check constraint dbo.Person.CK_Person_Name: check ([Name]<>'')
  missing index dbo.Person.IX_Person_Name: nonclustered (Name asc)
  missing table dbo.PersonPhones (with 3 columns, 1 primary key)
```

### 13.4 Coming from `DbLive.xunit` (xUnit v2)

The package `DbLive.xunit`, the integration for xUnit v2, was removed in DbLive 3.0.0. Its last version is 2.0.0. When you update the DbLive packages of a solution to 3.0.0 or later, replace it in the same change:

- `DbLive.xunit` 2.0.0 next to DbLive packages of 3.0.0 or later does not work, and neither the restore nor the build warns. Every test of the package fails: `System.MethodAccessException: Attempt by method 'DbLive.xunit. ...` (`[SqlFact]` in one failing test, "Exception during discovery"; verified).
- `DbLive.xunit` 3.0.0 does not exist: `NU1102: Unable to find package DbLive.xunit with version (>= 3.0.0)`.

Move the test project with the SQL tests to xUnit v3 (verified). Other test projects of the solution can stay on xUnit v2.

1. In the `.csproj`: replace the package `xunit` with `xunit.v3.mtp-off` (or `xunit.v3`, see the beginning of Section 13) and `DbLive.xunit` with `DbLive.xunit.v3`, and set `<OutputType>Exe</OutputType>`.
2. In the code: remove `(TestFixture = typeof(...))` from `[SqlFact]`, which takes the fixture from the `IClassFixture<T>` of the test class, and `using Xunit.Abstractions;` (`ITestOutputHelper` is in `Xunit` now). The names of the types and the namespace `DbLive.xunit` are the same.
3. For the other tests of that project follow the migration guide from v2 to v3 on xunit.net. For example, the methods of `IAsyncLifetime` return `ValueTask`.

To stay on xUnit v2, remove `DbLive.xunit` and use the types of `DbLive.Testing` in test classes of your own, as in any other test framework (Section 8.2; verified on xUnit v2): `DbLiveTestDatabase` in a class fixture, `DbLiveSqlTests.Get` as the `MemberData` of a `[Theory]`, `DbLiveDeploymentTest.RunAsync` in a `[Fact]`.

### 11.6 SQL tests in any test framework (namespace `DbLive.Testing`)

What `DbLive.xunit.v3` does, without a test framework: a test database for a test class, the SQL tests for discovery, the deployment test. `DbLive.xunit.v3` is built on these types (Section 13); the recipe for another framework is in Section 8.2, the one for MSTest in Section 18.12.

```csharp
public sealed class DbLiveTestDatabase : IAsyncDisposable
{
    public static Task<DbLiveTestDatabase> DeployAsync(IDbLiveFixtureBuilder fixtureBuilder, bool dropDatabaseOnDispose);
    public IDbLiveTester Tester { get; }    // RunTestAsync(writeLine, relativePath) for one SQL test (Section 11.4)
    public string ConnectionString { get; }   // of the deployed database, for C# tests (Section 8.2)
    public ValueTask DisposeAsync();
}

public static class DbLiveSqlTests
{
    public static IReadOnlyList<SqlTestInfo> Get(Assembly projectAssembly);
}

public sealed class SqlTestInfo
{
    public string RelativePath { get; }      // Tests/Orders/select-order.test.sql; ToString() returns it
    public string? SourceFilePath { get; }   // the .sql file in the source project; null without the ProjectDir metadata
}

public static class DbLiveDeploymentTest
{
    public static Task RunAsync(IDbLiveFixtureBuilder fixtureBuilder, Action<string> writeLine, bool dropDatabaseOnComplete);
}
```

- `DbLiveTestDatabase.DeployAsync` gets a new database from the fixture builder (Section 11.5) and deploys the project in one deployment: migrations, code and the breaking phase, with `CreateDbIfNotExists`, without the SQL tests, as the `[SqlFact]` fixture does (Section 13.2). A failed deployment drops the database when `dropDatabaseOnDispose` is true, disposes the builder and throws the error of the deployment as it is; when the drop fails too, it throws an `AggregateException` with both errors (the setup of a test class has no output for the error of the drop). `DisposeAsync` drops the database when `dropDatabaseOnDispose` is true, ending the sessions still open in it (Section 13.2), disposes the builder also when the drop fails, and does nothing on a second call. `Tester` must not be used after it. `ConnectionString` is the string that the fixture builder gave to `SetDbConnection`, unchanged, with the name of the new database: for C# tests on the test database (Section 8.2).
- `Tester.RunTestAsync` runs a SQL test in this database, and a test of a migration in a new one that it creates and, when `dropDatabaseOnDispose` is true, drops right after the test (Section 8.6).
- `DbLiveSqlTests.Get` reads the SQL tests of the project assembly: the files of the Tests folder, then the test files of the Code folder, then the tests of the migrations (Section 8.1), each sorted by relative path. Pass the path of each to `DbLiveTestDatabase.Tester`. Synchronous and without a database: it reads only the scripts embedded in the dll, so a static data source of a test framework can call it during discovery, and a new test file appears after a build. An error of the project is thrown, as when a deployment loads it: `ScriptsNotEmbeddedException`, an invalid `settings.json`, the checks of Section 4. `SourceFilePath` is `<ProjectDir>/<DbLiveScriptsFolder>/<relative path>` from the assembly metadata (Section 3.1), as for "go to source" of `[SqlFact]`; the file need not exist on the machine that runs the tests.
- `DbLiveDeploymentTest.RunAsync` is the deployment test of Section 13.3: a new database, the three deployments, the SQL tests after the first two, the schema check. The log of DbLive goes to `writeLine` (`LogTo(writeLine)`, Section 11.1). It throws `UnitTestsFailedException` (a SQL test failed), `SchemaChangedException` (the schema check) or the error of a deployment. With `dropDatabaseOnComplete` it drops the database at the end, also after a failed deployment: an error of that drop goes to `writeLine` and does not replace the error of the deployment.
- No `CancellationToken`: the API of DbLive takes none.

### 18.12 SQL tests on MSTest
There is no DbLive package for MSTest. The test project has these classes over the types of Section 11.6; copy them as they are. They give what Section 13 gives on xUnit: one test case per SQL test file named by its relative path, a new database per test class, the deployment test with the schema check (13.3), the log in the output of the test. Not "go to source" of the `.sql` file: MSTest has one source location per test method. The template (Section 18.1) creates xUnit v3 only.

Packages: `MSTest` and `DbLive.Testcontainers.MSSQL` (or `DbLive.Testcontainers.PostgreSQL`; without Docker the provider package, Section 13.1). Reference the SQL project. `dotnet new mstest` creates the project with a file `MSTestSettings.cs`: change `MethodLevel` to `ClassLevel` there, do not add a second `Parallelize` attribute (`CS0579`).

```csharp
// MSTestSettings.cs
[assembly: Parallelize(Scope = ExecutionScope.ClassLevel)]
```

```csharp
using DbLive.MSSQL;
using DbLive.Testing;
using System.Reflection;

/// <summary>Every SQL test file of MyDb is a test case of its own, named after its path.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class SqlTestFilesAttribute : Attribute, ITestDataSource
{
    public IEnumerable<object?[]> GetData(MethodInfo methodInfo)
        => DbLiveSqlTests.Get(typeof(MyDbMarker).Assembly).Select(test => new object?[] { test.RelativePath });

    public string? GetDisplayName(MethodInfo methodInfo, object?[]? data) => (string?)data?[0];
}

[TestClass]
public class SqlTests
{
    private static DbLiveTestDatabase? _database;

    public TestContext TestContext { get; set; } = null!;

    [ClassInitialize]
    public static async Task DeployAsync(TestContext _)
        => _database = await DbLiveTestDatabase.DeployAsync(
            new MsSqlContainerFixtureBuilder(typeof(MyDbMarker).Assembly),
            dropDatabaseOnDispose: true);

    [ClassCleanup]   // MSTest 3: [ClassCleanup(ClassCleanupBehavior.EndOfClass)]
    public static async Task DropAsync()
    {
        // null when the deployment failed: MSTest runs the cleanup then too.
        if (_database is not null)
        {
            await _database.DisposeAsync();
        }
    }

    [TestMethod]
    [SqlTestFiles]
    public async Task Sql(string testFileRelativePath)
    {
        TestRunResult result = await _database!.Tester.RunTestAsync(TestContext.WriteLine, testFileRelativePath);
        Assert.IsTrue(result.IsSuccess, result.ErrorMessage);
    }
}
```

```csharp
using DbLive.MSSQL;
using DbLive.Testing;

[TestClass]
public class DeploymentTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public Task ReleaseDeploys() => DbLiveDeploymentTest.RunAsync(
        new MsSqlContainerFixtureBuilder(typeof(MyDbMarker).Assembly),
        TestContext.WriteLine,
        dropDatabaseOnComplete: true);
}
```

- `Parallelize(Scope = ExecutionScope.ClassLevel)`: the test classes run in parallel, each on its own database, the SQL tests of a class one at a time. With `MethodLevel` the SQL tests of the class run in parallel on one database and fail with deadlocks (Msg 1205, verified: 14 tests at once). A project that keeps `MethodLevel` for its C# tests puts `[DoNotParallelize]` on `SqlTests` (verified).
- A `.runsettings` file with `<MSTest><Parallelize><Scope>` overrides the `Parallelize` attribute (verified): `MethodLevel` there brings the deadlocks back although `MSTestSettings.cs` says `ClassLevel`. Typical sign: the SQL tests fail with Msg 1205 in the IDE and pass in `dotnet test`, which uses the file only with `--settings` or the MSBuild property `RunSettingsFilePath`. Fix: `ClassLevel` in the file, or no `<Parallelize>` there. `[DoNotParallelize]` on `SqlTests` holds against the file too (verified).
- The attribute, not `[DynamicData]`: an error of the project (`ScriptsNotEmbeddedException`, an invalid `settings.json`, the checks of Section 4) then fails the test `Sql` with its own message. `[DynamicData]` reports only `Exception has been thrown by the target of an invocation.` (verified on MSTest 3.6.1 and 4.5.3).
- MSTest 3: `[ClassCleanup(ClassCleanupBehavior.EndOfClass)]`; without it the databases are dropped at the end of the test assembly. MSTest 4 cleans up at the end of the class and has no `ClassCleanupBehavior`: the argument does not compile there.
- The tests of the migrations (Section 8.6) are test cases of `Sql` too, each in a new database of its own; the classes above need no change for them (verified on MSTest 4.5.3).
- A SQL project without a SQL test fails the test `Sql`: `Property or method GetData on SqlTestFilesAttribute returns empty IEnumerable<object[]>.`
- `dotnet test` works in its default VSTest mode, without a `global.json`.
- Run one test: `dotnet test --filter "Name~get_user"` (verified on MSTest 4.5.3). Not `DisplayName`, the property of xUnit: with it MSTest finds no test, and `dotnet test` still exits with 0. The rest is in Section 13.2.
- The project `src/Demo/DemoMSSQL.MSTest.Tests` of the DbLive repository is this recipe and runs in its CI.
