---
type: chore
priority: medium
created: 2026-12-25
closed: 2026-12-25
---
# DbLive's own test projects on xUnit v3

## Release note
None. Test projects only.

## Problem
`DbLive.Tests`, `DbLive.MSSQL.Tests`, `DbLive.PostgreSQL.Tests` and `DbLive.Tests.Common` are on xUnit v2, which gets security fixes only (0099-15). All three test projects reference `DbLive.xunit`, so that package cannot be removed before they move: a test project references xUnit v2 or v3, never both.

xUnit v2 also costs something here. It has no assembly fixtures, so the provider tests use `Xunit.Extensions.AssemblyFixture`, and 71 test files suppress `xUnit1041` with "AssemblyFixture will be properly supported in xUnit v3. waiting."

## Fix
- [x] The three test projects: `xunit.v3.mtp-off` in place of `xunit` and `xunit.analyzers`, `<OutputType>Exe</OutputType>`, no `using Xunit.Abstractions;`.
- [x] References to `DbLive.xunit`: `DbLive.MSSQL.Tests` takes `DbLive.xunit.v3` (it uses `LogToXUnitOutput`). `DbLive.PostgreSQL.Tests` has no `using DbLive.xunit;`, so it should need neither. `DbLive.Tests` needs neither after the next item.
- [x] The tests of the v2 adapter in `DbLive.Tests`:
  - `Deploy/DeploymentTestTests.cs` is the full test of the core `DbLiveDeploymentTest` (the order of the deployments, the schema check, the drop), written through `DeploymentTest` of `DbLive.xunit`. Keep the tests, call `DbLiveDeploymentTest.RunAsync`, and move them to `Testing/DbLiveDeploymentTestTests.cs`. Correct the comment there.
  - `SqlTest/` goes: `DbLive.xunit.v3.Tests` has these tests for v3, and `DbLiveTestDatabaseTests` has the drop that fails.
  - `Scripts/` stays, `DbLiveSqlTestsTests`, `FixtureBuilderTests` and `DbLiveBuilderExtensionsTests` read it.
- [x] Assembly fixtures: `[assembly: AssemblyFixture(typeof(SqlServerIntegrationFixture))]`, and the same with `PostgreSqlFixture`, in place of `IAssemblyFixture<T>` and the `TestFramework` attribute. Delete the 71 suppressions.
- [x] `IAsyncLifetime`: `InitializeAsync` and `DisposeAsync` return `ValueTask` (14 methods in 9 files).
- [x] `[assembly: CollectionBehavior(MaxParallelThreads = 0)]` does not compile on xunit.v3 4.x (CS0619). Delete it: 0 is the default, the number of processors. In `DbLive.Tests.Common`, which is not a test project, it does nothing.
- [x] `DbLive.Tests.Common`: `AddXUnitLogger` on `WriteLineSink` of `DbLive` in place of `Serilog.Sinks.XUnit`, which is for xUnit v2. Only `DbLive.PostgreSQL.Tests` uses `AddXUnitLogger` and `IntegrationTestsBase`: moved there, they need no new `InternalsVisibleTo`.
- [x] `xUnit1051` (pass `TestContext.Current.CancellationToken`) is an error here because of `TreatWarningsAsErrors`: 41 places in 12 files. Turn the rule off in the three projects: these tests have nothing to cancel.
- [x] `DbLiveCompatibilityTests.AllowedVersions`: `(Version?)null`, a plain `null` is ambiguous in `TheoryData` of v3 (CS0121).
- [x] `src/Directory.Packages.props`: remove `xunit`, `xunit.analyzers`, `Xunit.Extensions.AssemblyFixture`, `Serilog.Sinks.XUnit`; correct the comment of `xunit.v3.mtp-off`, which gives the xUnit v2 projects as its reason.

`dotnet test` of the solution stays in VSTest mode with `xunit.v3.mtp-off`. Moving it to Microsoft.Testing.Platform is not part of this task.

## Done when
- [x] No project of `src/DbLive.sln` except `DbLive.xunit` references xUnit v2
- [x] The same tests as before pass, except those of the v2 adapter: compare the number of tests of each project
- [x] No suppression of `xUnit1041` is left

## Notes
- Maintainer, 2026-12-25 (chat): everything moves to xUnit v3.
- After this task `DbLive.xunit` has no tests, so 0099-15 goes into the same release.
- **Trial (verified 2026-12-25, on a copy of the repository, `xunit.v3.mtp-off` 4.0.3).** Everything under Fix was tried except the move of `DeploymentTestTests` (the trial deleted it) and the PostgreSQL project without a reference to an adapter; `AddXUnitLogger` stayed in `DbLive.Tests.Common` with an `InternalsVisibleTo`. Nothing else had to change to build. The tests that ran (`Category!=LocalOnly`):
  - `DbLive.Tests`: 927 pass.
  - `DbLive.PostgreSQL.Tests`: 146 pass.
  - `DbLive.MSSQL.Tests`: 241 pass.
- **xUnit v3 shortens long arguments in the names of theory tests differently** (verified by comparing the `.trx` files before and after): 7 tests of `DbLive.Tests` and 4 of `DbLive.MSSQL.Tests` have another display name, the tests are the same.
- Found here, not part of this task: `0099-14-01-ci-tests-not-one-at-a-time.md`.

## Result
- `DbLive.Tests`, `DbLive.MSSQL.Tests` and `DbLive.PostgreSQL.Tests` are on `xunit.v3.mtp-off`, changed as under "Fix". Only `DbLive.xunit` itself references xUnit v2 now (0099-15). `DbLive.PostgreSQL.Tests` needs no adapter.
- `DeploymentTestTests` moved into `DbLiveDeploymentTestTests` on `DbLiveDeploymentTest.RunAsync`. Its test of a drop that fails after a failed deployment was then the same as one already there: they are one test, with the checks of both.
- `AddXUnitLogger` is in `ServiceCollectionExtensions` of `DbLive.PostgreSQL.Tests`, next to `IntegrationTestsBase`; the commented-out code of the old file is gone.
- Two comments corrected: `TestsWithoutXunitRecipeTests` named a section of the docs that has another title now, `DbLive.xunit.v3.Tests.csproj` gave xUnit v2 in the other test projects as the reason to be a project of its own.
- Tests (`Category!=LocalOnly`), all pass, before and after:
  - `DbLive.Tests`: 944 and 931. The 12 tests of the v2 adapter in `SqlTest/` are gone, and two tests became one (above).
  - `DbLive.MSSQL.Tests`: 241 and 241, the log of DbLive is in the output of 159 of them, as before.
  - `DbLive.PostgreSQL.Tests`: 146 and 146, the log in 125, as before.
  - The whole solution, `dotnet test src/DbLive.sln -m:1`: 1385 tests in 8 projects, on the .NET 11 SDK.
- Not run: the Test Explorer of Visual Studio.
