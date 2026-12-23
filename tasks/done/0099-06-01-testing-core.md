---
type: feature
priority: medium
created: 2026-11-29
closed: 2026-11-29
---
# A core for SQL tests without a test framework

## Release note
New in `DbLive`, namespace `DbLive.Testing`: SQL tests in any test framework, without `DbLive.xunit`.

- `DbLiveTestDatabase.DeployAsync(fixtureBuilder, dropDatabaseOnDispose)`: a new database for a test class, deployed once. `Tester.RunTestAsync` runs one SQL test on it, `DisposeAsync` drops it.
- `DbLiveSqlTests.Get(assembly)`: the SQL tests of the project, one `SqlTestInfo` per file (`RelativePath`, `SourceFilePath`), for the data source of a data-driven test. It reads the dll and needs no database.
- `DbLiveDeploymentTest.RunAsync(fixtureBuilder, writeLine, dropDatabaseOnComplete)`: the deployment test, with the log of DbLive written to a delegate.
- `LogTo(Action<string> writeLine, LogLevel minimumLevel = LogLevel.Information)` on `DbLiveBuilder`: the log of DbLive, one line per event, for the output of a test.

The docs describe SQL tests in a test framework other than xUnit with these types. On a server of your own the test database now gets a random name and DbLive drops it, so the SQL that dropped a database with a fixed name before the deployment is no longer needed. `DbLive.xunit` is built on these types; its API and its behavior do not change. It no longer depends on `Serilog.Sinks.XUnit`: a test project that uses that sink itself must reference it.

## Goal
Public types in `DbLive` that do what `DbLive.xunit` does, without depending on a test framework. They own a test database, list the SQL tests for discovery, run the deployment test and write the log to a delegate. Every adapter (0099-06-02 to 0099-06-05) builds on them, and so can a user of any framework. `DbLive.xunit` becomes a thin adapter over them.

## Where
- `src/DbLive.xunit/SqlTest/DbLiveTestFixture.cs` deploys into a new database (`IDbLiveFixtureBuilder.GetBuilderAsync`, then `DeployAsync` with breaking and without tests) and exposes `Tester`. It drops the database through the internal `IDbLiveDA.DropDbAsync`.
- `src/DbLive.xunit/SqlTest/SqlFactDiscoverer.cs` reads the tests of the project (`DbLiveTestFixture.GetTestsAsync`). It finds the source folder of the scripts with `GetSourceScriptsPath`, from the `ProjectDir` and `DbLiveScriptsFolder` metadata of the assembly.
- `src/DbLive.xunit/Deploy/DeploymentTest.cs` runs the three deployments and the schema check on the internal `IDbLiveDA`, `SchemaSnapshot` and `SchemaDiff`. Its log goes to `ITestOutputHelper` through `LogToXUnitOutput` (`Serilog.Sinks.XUnit`).
- `src/DbLive/Testing/IDbLiveTester.cs`: `RunTestAsync` already writes the output of one test to an `Action<string>`, with no dependency on a test framework.
- `DbLive.xunit` sees the internals of `DbLive` through `InternalsVisibleTo` in `src/DbLive/DbLive.csproj`. A new adapter should not need that.

## Plan
The API as built (`src/DbLive/Testing`):

```csharp
namespace DbLive.Testing;

// Owns a test database. Gets a builder from the fixture builder and deploys the project: migrations, code and
// breaking, without the SQL tests. A failed deployment drops the database (when asked) and disposes the builder itself.
// DisposeAsync drops the database when dropDatabaseOnDispose is true, then disposes the builder.
public sealed class DbLiveTestDatabase : IAsyncDisposable
{
    public static Task<DbLiveTestDatabase> DeployAsync(IDbLiveFixtureBuilder fixtureBuilder, bool dropDatabaseOnDispose);
    public IDbLiveTester Tester { get; }
    public ValueTask DisposeAsync();
}

// The SQL tests of a project, for discovery: one per test file.
public static class DbLiveSqlTests
{
    public static IReadOnlyList<SqlTestInfo> Get(Assembly projectAssembly);
}

public sealed class SqlTestInfo
{
    public string RelativePath { get; }      // Tests/Orders/select-order.test.sql; ToString() returns it
    public string? SourceFilePath { get; }   // the .sql file in the source project; null without the ProjectDir metadata
}

// The deployment test of Section 13.3: three deployments, the SQL tests and the schema check. The log goes to writeLine.
public static class DbLiveDeploymentTest
{
    public static Task RunAsync(IDbLiveFixtureBuilder fixtureBuilder, Action<string> writeLine, bool dropDatabaseOnComplete);
}

// In DbLive.DbLiveBuilderExtensions: the DbLive log, one line per event, in the same format LogToXUnitOutput wrote before.
public static DbLiveBuilder LogTo(this DbLiveBuilder builder, Action<string> writeLine);
```

Steps:
- [x] Decide the open questions below.
- [x] Add the types with unit tests in `src/DbLive.Tests`, and integration tests on both providers (`DbLive.MSSQL.Tests`, `DbLive.PostgreSQL.Tests`). The tests check that the database is created and dropped (also after a failed deployment), that the deployment test fails on a schema change, and that the log reaches the delegate.
- [x] Rebuild `DbLive.xunit` on the core: `DbLiveTestFixture`, `SqlFactDiscoverer`, `DeploymentTest` and `LogToXUnitOutput` call it. Its public API stays the same (`PublicAPI.Shipped.txt` of `DbLive.xunit` unchanged), and its tests pass unchanged.
- [x] Make `DbLive.xunit` use no internals of `DbLive`, and remove its line from the `InternalsVisibleTo` list in `DbLive.csproj`. This proves that an adapter can be written on the public API alone.
- [x] Rewrite the recipe without xUnit (Section 8.2) on the core. `DbLiveTestDatabase` drops the database, so the docs no longer need the SQL that drops a database with a fixed name. `TestsWithoutXunitRecipeTests` (both providers) follows the new recipe.

Open questions:
- [x] Should the core live in `DbLive` (namespace `DbLive.Testing`) or in a package of its own (`DbLive.Testing`)? Proposed: in `DbLive`. `IDbLiveTester` and `IDbLiveFixtureBuilder` are there already, the core needs no new dependency, and a separate package of four types would be one more package to install for every framework. Maintainer, 2026-11-29: as proposed, in `DbLive`.
- [x] Should the schema check of the deployment test without xUnit stay internal? Proposed: yes. The core runs the check inside `DbLive`, and the result is `SchemaChangedException`, which is already public and lists the differences in its message. `SchemaSnapshot` stays internal. Maintainer, 2026-11-29: as proposed.
- [x] What should the types be called? The names must not clash with the types of `DbLive.xunit` (`DbLiveTestFixture`, `DeploymentTest`). A `[SqlFact]` test class has both `using DbLive.Testing;` and `using DbLive.xunit;`, so two types with the same name there are an ambiguous reference (CS0104). Taken: the names of the sketch, `DbLiveTestDatabase`, `DbLiveSqlTests`, `SqlTestInfo`, `DbLiveDeploymentTest`; the parameter is `dropDatabaseOnDispose`, after `dropDatabaseOnComplete` of the existing types, not `dropOnDispose` of the sketch. They can still change until the release (Notes, 2026-11-29).
- [x] Should the discovery API be sync or async? NUnit `TestCaseSource` and MSTest `DynamicData` read a static member, so they need it sync. xUnit v3 data attributes and TUnit data sources can be async. Proposed: a sync `Get`, because the project load only reads embedded resources. Maintainer, 2026-11-29: as proposed.
- [x] Should `LogTo(Action<string>)` be added to `DbLive`? Then `LogToXUnitOutput` calls it, and `DbLive.xunit` drops `Serilog.Sinks.XUnit`. Check that the lines in the test output stay the same (the output template of `Serilog.Sinks.XUnit`). Also check that `xunit.extensibility.execution` still sets the minimum xunit version for users (0096-117). Maintainer, 2026-11-29: yes. Both checked, see Notes.

## Docs to update
- `docs/llms-full.txt` §8.2 (the recipe without xUnit, "A test database without xUnit"), §11 (the new types), §11.4 (`RunTestAsync` "used by [SqlFact]"), §13 (the fixture and the deployment test are adapters over the core)
- `docs/llms.txt` (the line on SQL tests)
- `docs/unit-testing/index.md` ("Running all tests without xUnit", "A test database without xUnit")
- `Development.md` (who sees the internals through `InternalsVisibleTo`)

## Done when
- [x] The core added, with unit tests and integration tests on both providers
- [x] `DbLive.xunit` runs on the core, with its public API unchanged and its tests passing
- [x] The recipe without xUnit uses the core, and its test follows the recipe
- [x] Docs updated

## Notes
- Cancellation is out of scope: the public API of `DbLive` takes no `CancellationToken` now (no `CancellationToken` in `PublicAPI.Shipped.txt`). xUnit v3, MSTest and TUnit give a test a token. Supporting it would be a task of its own across the whole API.
- Maintainer, 2026-11-29 (chat): all the frameworks of 0099-06 go to one release, so the adapters are implemented before it. The API of the core reaches users only together with 0099-06-02 and 0099-06-03, and those tasks may change it when their spikes need it. A change of a name or a signature corrects the release note of this task (AGENTS.md, "Close", step 2).
- Maintainer, 2026-11-29 (chat): implement the task with the proposed answers of the open questions.
- Verified: the default output template of `Serilog.Sinks.XUnit` 3.0.19 is `[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}` (read from the strings of its dll in the NuGet cache), and its sink writes the rendered text trimmed (`Trim` among its member references). `WriteLineSink` (`src/DbLive/Common/WriteLineSink.cs`) uses the same template and trims too, so the lines in the output of an xUnit test stay the same; `DbLiveBuilderExtensionsTests.LogTo_WriteLine_...` checks the format.
- `WriteLineSink` calls the delegate under a lock: `RunAllTestsAsync` logs from the tests running in parallel, and a delegate of the user (`List<string>.Add`) need not be thread-safe. The minimum level is Information, as with `LogToConsole` and the old `LogToXUnitOutput`.
- `DbLive.xunit` no longer references `Serilog.Sinks.XUnit`. Its direct dependency on `xunit.extensibility.execution` 2.9.2 (0096-117) is unchanged and still sets the minimum xunit of its users; it also brings `ITestOutputHelper` (`xunit.abstractions`).
- Decision: a failed `DbLiveTestDatabase.DeployAsync` cleans up itself, since its caller gets no object to dispose: it drops the database (with `dropDatabaseOnDispose`), disposes the builder and rethrows the error of the deployment. When the drop fails too, it throws an `AggregateException` with both errors: the setup of a test class has no output to write the error of the drop to. Before, xUnit called `DisposeAsync` of a fixture whose `InitializeAsync` had failed and reported both errors; the `AggregateException` keeps both. `DbLiveDeploymentTest` has `writeLine` and keeps the rule of `DeploymentTest`: the error of the drop goes to the output, the error of the deployment is thrown.
- `LogTo(null!)` is now ambiguous between the two overloads (CS0121), so `LogTo_Null_Throws` casts the null. A user who passes a literal `null` gets a compile error instead of `ArgumentNullException`.
- The tests of `DbLive.xunit` in `DbLive.Tests` (`DeploymentTestTests`, `DbLiveTestFixtureTests`, `SqlFactDiscovererTests`) pass unchanged, except the tests of `GetSourceScriptsPath`: the method moved to `DbLiveSqlTests`, and its tests moved with it to `DbLiveSqlTestsTests`. `EmbeddedScriptsParityTests` calls it there.
- `SchemaCheckTests` (both providers) call `DbLiveDeploymentTest.RunAsync` directly: the schema check is in the core now.
- The old recipe test ran the recipe twice in one process, because the drop of a database with a fixed name met the connections of the previous run in the pool (`ClearPool`, `57P01` on PostgreSQL). With a random name per run the next run never reuses a connection string, and the drop of DbLive ends the sessions of the database itself (0096-105), so the new recipe test does not repeat the run. It wraps the fixture builder of the recipe only to learn the names of its databases and check that they are dropped.

## Result
- The core in `DbLive`, namespace `DbLive.Testing`: `DbLiveTestDatabase`, `DbLiveSqlTests`, `SqlTestInfo`, `DbLiveDeploymentTest`, and `LogTo(Action<string>)` in `DbLiveBuilderExtensions` (internal `WriteLineSink`). The deployment test and `GetSourceScriptsPath` moved there from `DbLive.xunit`. 13 lines added to `src/DbLive/PublicAPI.Shipped.txt`; `PublicAPI.Shipped.txt` of `DbLive.xunit` unchanged.
- `DbLive.xunit` over the core: `DbLiveTestFixture` holds a `DbLiveTestDatabase`, `SqlFactDiscoverer` reads `DbLiveSqlTests.Get`, `DeploymentTest.DeployAsync` calls `DbLiveDeploymentTest.RunAsync(…, output.WriteLine, …)`, `LogToXUnitOutput` calls `LogTo(output.WriteLine)`. It uses no internals of `DbLive`: its line is gone from `InternalsVisibleTo`, and it no longer references `Serilog.Sinks.XUnit`.
- Tests: unit tests `DbLiveTestDatabaseTests`, `DbLiveDeploymentTestTests`, `DbLiveSqlTestsTests` and the `LogTo` tests in `DbLiveBuilderExtensionsTests`; `TestDatabaseTests` on both providers (a test database deployed, a test run and the database dropped; kept without the drop; dropped after a failed deployment; the deployment test logs to the delegate and drops its database, also after a failed deployment); `SchemaCheckTests` on the core; `TestsWithoutXunitRecipeTests` on both providers rewritten to the new recipe (the deployment test in one test, every SQL test as a test case on a test database of `MsSqlFixtureBuilder` / `PostgreSqlFixtureBuilder`).
- Docs: `docs/llms-full.txt` §1, §2, §3.3, §8.2 (the recipe without xUnit v2 on the core; the recipe with a fixed name and the drop SQL removed), §11, §11.1 (`LogTo(Action<string>)`), §11.2, §11.4, §11.5, the new §11.6, §12, §13, §19; `docs/llms.txt`; `docs/unit-testing/index.md` ("SQL tests without xUnit v2", "Testing a database that is already deployed"); the links to the old section in `docs/deployment/index.md` and `docs/features/project-id.md`; `src/DbLive/README.md`; `Development.md`.
