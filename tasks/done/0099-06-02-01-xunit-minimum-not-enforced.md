---
type: bug
priority: medium
created: 2026-11-29
closed: 2026-12-24
---
# An xunit below the minimum restores with a warning, and `dotnet test` finds no test

## Release note
None. Docs only: what the restore says about an `xunit` or `xunit.v3` below the minimum.

## Problem
As reported on 2026-11-29. Two points turned out wrong for xUnit v2, see Notes, 2026-12-24: `dotnet test` finds the tests, and it is not a regression against 2.0.0.

The docs say that a test project on an `xunit` older than 2.9.2 fails to restore with `NU1107: Version conflict detected for xunit.extensibility.core` (`docs/llms-full.txt` §13, `docs/unit-testing/index.md`, 0096-117). In this branch it restores, with warnings only (verified 2026-11-29, below). The same holds for `DbLive.xunit.v3` and an `xunit.v3` older than 3.0.0 (0099-06-02), and there `dotnet test` then finds no test in the project at all, also no C# test, and exits with 0: a green run that tested nothing.

Cause: NuGet takes the nearer dependency. `DbLive.xunit` references `xunit.extensibility.execution` 2.9.2 directly, one level nearer than the exact version that `xunit.core` of the user pins, so 2.9.2 wins with `NU1608`. The `NU1107` of 0096-117 came from the chain `DbLive.xunit -> Serilog.Sinks.XUnit -> xunit.extensibility.core (>= 2.9.2)`, at the same depth as the pin of `xunit.core`. 0099-06-01 removed `Serilog.Sinks.XUnit`, and with it the error; its Notes say the direct dependency "still sets the minimum xunit of its users", which was not checked by a restore.

For xUnit v3 no dependency gives the error: `xunit.v3.runner.inproc.console` 3.0.0, which pins `xunit.v3.extensibility.core` at the same depth as `xunit.v3.core` 2.x does, gave `NU1107` through a `ProjectReference` to `DbLive.xunit.v3`, but not through the package (verified, Notes of 0099-06-02).

For xUnit v2 this is a regression against 2.0.0, which had the error through `Serilog.Sinks.XUnit`; 0099-06-01 is not released yet and goes to the same release as this task (0099-06, Notes). The release note of 0096-117 (2.0.0) promised the error.

## Where
- `src/DbLive.xunit/DbLive.xunit.csproj`, `src/DbLive.xunit.v3/DbLive.xunit.v3.csproj`, `src/Directory.Packages.props`
- `docs/llms-full.txt` §13 and §13.4, `docs/unit-testing/index.md`

## Fix
- [x] Which way? (a) A `buildTransitive` targets file in each package that fails the build when the xunit (v2) or `xunit.v3` of the project is below the minimum, with a message that names the package to update. It needs the resolved version of a package that the user's xunit pins and DbLive does not: for example `NuGetPackageVersion` of the reference from `xunit.assert` / `xunit.v3.assert`, which a project without the assertions does not have. (b) Keep the warning and say in the docs what it means and how to fix it (done for xUnit v3 in 0099-06-02). Proposed: (b); a test project on an old xunit is a one-time setup error that the warning names, and (a) is code in every user build for it. Maintainer, 2026-11-29 (chat): (b) for `DbLive.xunit.v3`, done in 0099-06-02; `DbLive.xunit` is still open. Maintainer, 2026-12-24 (chat): (b) for `DbLive.xunit` too, correct the docs.

## Docs to update
- `docs/llms-full.txt` §13 (the `NU1107` of xUnit v2) and §13.4 (the .NET 8 SDK)
- `docs/unit-testing/index.md` ("Running tests in Visual Studio and CI", "xUnit v3")

## Done when
- [x] Decided and done for both packages
- [x] Docs updated

## Notes
- **Verified 2026-11-29**, the packages of this branch from a local feed (`0.0.1-pkgtest.*`). A project with `DbLive.xunit` and `xunit` 2.4.2: restore with two `NU1608` (`xunit.core 2.4.2 requires xunit.extensibility.core (= 2.4.2)` and `... xunit.extensibility.execution (= 2.4.2)`), no error; `dotnet test` not run. An executable project with `DbLive.xunit.v3`, `xunit.v3` 2.0.3, `Microsoft.NET.Test.Sdk` and `xunit.runner.visualstudio` 3.1.5 and one `[Fact]`: restore with `NU1608`, build passes, `dotnet test` prints "No test is available" and exits with 0; the executable itself runs the test.
- **Verified 2026-12-24: the SDK decides between the error and the warning.** Packages of this branch and the published `DbLive.xunit` 2.0.0, each with `xunit` 2.4.2: `NU1107` and a failed restore on the .NET 8 SDK (8.0.428), `NU1608` and a restore that succeeds on 9.0.321, 10.0.303 and 11.0.101. With `RestoreUseLegacyDependencyResolver=true` the 11.0.101 SDK gives `NU1107` too, so the difference is the dependency resolver of NuGet. The same for `DbLive.xunit.v3` with `xunit.v3` 2.0.3: `NU1107` on 8.0.428, `NU1608` on 11.0.101.
- **So it is not a regression of 0099-06-01.** 2.0.0, with `Serilog.Sinks.XUnit`, gives the same messages. 0096-117 checked the restore through a `ProjectReference`, not through the package.
- **Verified 2026-12-24: on xUnit v2 the tests are found.** `DbLive.xunit` of this branch on the .NET 11 SDK, `net10.0`, with `xunit` 2.4.2, 2.8.1 and 2.9.1 and `xunit.runner.visualstudio` 3.1.5, and `xunit` 2.4.2 also with the runners 2.4.5 and 2.8.2: `dotnet test` finds the `[Fact]`, `[Theory]` and `[SqlFact]` tests, a failing test fails the run (exit code 1), and an error of the discoverer is a failing test ("Exception during discovery"), all as on 2.9.2. With `xunit` 2.4.2 every `.sql` file is a test case. The SQL itself was not run: the scratch fixture has no database.
- Tried for xUnit v2: a dependency on `xunit.core` 2.9.2 in place of `xunit.extensibility.execution`. Still `NU1608` (one instead of two), no error. Without `ExcludeAssets="build;buildMultitargeting"` its props set `IsTestProject=true`, and `dotnet pack` writes no package and exits with 0. Dropped.
- (a) would fail the build of xUnit v2 projects whose tests run.

## Result
- No change in the packages. The docs say for both packages what the restore says about an older xunit, `NU1608` or on the .NET 8 SDK `NU1107`, and to update the `xunit` or `xunit.v3` package: `docs/llms-full.txt` §13 and §13.4, `docs/unit-testing/index.md`.
- The comments on the minimum versions in `src/DbLive.xunit/DbLive.xunit.csproj` and `src/Directory.Packages.props` say the same.
- Tests: none added; checked with scratch projects on packed packages (Notes).
