---
type: feature
priority: medium
created: 2026-11-29
---
# A core for SQL tests without a test framework

## Goal
Public types in `DbLive` that do what `DbLive.xunit` does, without depending on a test framework. They own a test database, list the SQL tests for discovery, run the deployment test and write the log to a delegate. Every adapter (0099-06-02 to 0099-06-05) builds on them, and so can a user of any framework. `DbLive.xunit` becomes a thin adapter over them.

## Where
- `src/DbLive.xunit/SqlTest/DbLiveTestFixture.cs` deploys into a new database (`IDbLiveFixtureBuilder.GetBuilderAsync`, then `DeployAsync` with breaking and without tests) and exposes `Tester`. It drops the database through the internal `IDbLiveDA.DropDbAsync`.
- `src/DbLive.xunit/SqlTest/SqlFactDiscoverer.cs` reads the tests of the project (`DbLiveTestFixture.GetTestsAsync`). It finds the source folder of the scripts with `GetSourceScriptsPath`, from the `ProjectDir` and `DbLiveScriptsFolder` metadata of the assembly.
- `src/DbLive.xunit/Deploy/DeploymentTest.cs` runs the three deployments and the schema check on the internal `IDbLiveDA`, `SchemaSnapshot` and `SchemaDiff`. Its log goes to `ITestOutputHelper` through `LogToXUnitOutput` (`Serilog.Sinks.XUnit`).
- `src/DbLive/Testing/IDbLiveTester.cs`: `RunTestAsync` already writes the output of one test to an `Action<string>`, with no dependency on a test framework.
- `DbLive.xunit` sees the internals of `DbLive` through `InternalsVisibleTo` in `src/DbLive/DbLive.csproj`. A new adapter should not need that.

## Plan
A sketch. The names are not decided yet (see the open questions):

```csharp
namespace DbLive.Testing;

// Owns a test database. Gets a builder from the fixture builder and deploys the project: migrations, code and
// breaking, without the SQL tests. DisposeAsync drops the database when dropOnDispose is true, then disposes the builder.
public sealed class DbLiveTestDatabase : IAsyncDisposable
{
    public static Task<DbLiveTestDatabase> DeployAsync(IDbLiveFixtureBuilder fixtureBuilder, bool dropOnDispose);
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
    public string RelativePath { get; }      // Tests/Orders/select-order.test.sql
    public string? SourceFilePath { get; }   // the .sql file in the source project; null without the ProjectDir metadata
}

// The deployment test of Section 13.3: three deployments, the SQL tests and the schema check. The log goes to writeLine.
public static class DbLiveDeploymentTest
{
    public static Task RunAsync(IDbLiveFixtureBuilder fixtureBuilder, Action<string> writeLine, bool dropDatabaseOnComplete);
}

// In DbLive.DbLiveBuilderExtensions: the DbLive log, one line per event, in the same format LogToXUnitOutput writes now.
public static DbLiveBuilder LogTo(this DbLiveBuilder builder, Action<string> writeLine);
```

Steps:
- [ ] Decide the open questions below.
- [ ] Add the types with unit tests in `src/DbLive.Tests`, and integration tests on both providers (`DbLive.MSSQL.Tests`, `DbLive.PostgreSQL.Tests`). The tests check that the database is created and dropped (also after a failed deployment), that the deployment test fails on a schema change, and that the log reaches the delegate.
- [ ] Rebuild `DbLive.xunit` on the core: `DbLiveTestFixture`, `SqlFactDiscoverer`, `DeploymentTest` and `LogToXUnitOutput` call it. Its public API stays the same (`PublicAPI.Shipped.txt` of `DbLive.xunit` unchanged), and its tests pass unchanged.
- [ ] Make `DbLive.xunit` use no internals of `DbLive`, and remove its line from the `InternalsVisibleTo` list in `DbLive.csproj`. This proves that an adapter can be written on the public API alone.
- [ ] Rewrite the recipe without xUnit (Section 8.2) on the core. `DbLiveTestDatabase` drops the database, so the docs no longer need the SQL that drops a database with a fixed name. `TestsWithoutXunitRecipeTests` (both providers) follows the new recipe.

Open questions:
- [ ] Should the core live in `DbLive` (namespace `DbLive.Testing`) or in a package of its own (`DbLive.Testing`)? Proposed: in `DbLive`. `IDbLiveTester` and `IDbLiveFixtureBuilder` are there already, the core needs no new dependency, and a separate package of four types would be one more package to install for every framework.
- [ ] Should the schema check of the deployment test without xUnit stay internal? Proposed: yes. The core runs the check inside `DbLive`, and the result is `SchemaChangedException`, which is already public and lists the differences in its message. `SchemaSnapshot` stays internal.
- [ ] What should the types be called? The names must not clash with the types of `DbLive.xunit` (`DbLiveTestFixture`, `DeploymentTest`). A `[SqlFact]` test class has both `using DbLive.Testing;` and `using DbLive.xunit;`, so two types with the same name there are an ambiguous reference (CS0104).
- [ ] Should the discovery API be sync or async? NUnit `TestCaseSource` and MSTest `DynamicData` read a static member, so they need it sync. xUnit v3 data attributes and TUnit data sources can be async. Proposed: a sync `Get`, because the project load only reads embedded resources.
- [ ] Should `LogTo(Action<string>)` be added to `DbLive`? Then `LogToXUnitOutput` calls it, and `DbLive.xunit` drops `Serilog.Sinks.XUnit`. Check that the lines in the test output stay the same (the output template of `Serilog.Sinks.XUnit`). Also check that `xunit.extensibility.execution` still sets the minimum xunit version for users (0096-117).

## Docs to update
- `docs/llms-full.txt` §8.2 (the recipe without xUnit, "A test database without xUnit"), §11 (the new types), §11.4 (`RunTestAsync` "used by [SqlFact]"), §13 (the fixture and the deployment test are adapters over the core)
- `docs/llms.txt` (the line on SQL tests)
- `docs/unit-testing/index.md` ("Running all tests without xUnit", "A test database without xUnit")
- `Development.md` (who sees the internals through `InternalsVisibleTo`)

## Done when
- [ ] The core added, with unit tests and integration tests on both providers
- [ ] `DbLive.xunit` runs on the core, with its public API unchanged and its tests passing
- [ ] The recipe without xUnit uses the core, and its test follows the recipe
- [ ] Docs updated

## Notes
- Cancellation is out of scope: the public API of `DbLive` takes no `CancellationToken` now (no `CancellationToken` in `PublicAPI.Shipped.txt`). xUnit v3, MSTest and TUnit give a test a token. Supporting it would be a task of its own across the whole API.
