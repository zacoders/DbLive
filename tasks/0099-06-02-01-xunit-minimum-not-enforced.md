---
type: bug
priority: medium
created: 2026-11-29
---
# An xunit below the minimum restores with a warning, and `dotnet test` finds no test

## Problem
The docs say that a test project on an `xunit` older than 2.9.2 fails to restore with `NU1107: Version conflict detected for xunit.extensibility.core` (`docs/llms-full.txt` §13, `docs/unit-testing/index.md`, 0096-117). In this branch it restores, with warnings only (verified 2026-11-29, below). The same holds for `DbLive.xunit.v3` and an `xunit.v3` older than 3.0.0 (0099-06-02), and there `dotnet test` then finds no test in the project at all, also no C# test, and exits with 0: a green run that tested nothing.

Cause: NuGet takes the nearer dependency. `DbLive.xunit` references `xunit.extensibility.execution` 2.9.2 directly, one level nearer than the exact version that `xunit.core` of the user pins, so 2.9.2 wins with `NU1608`. The `NU1107` of 0096-117 came from the chain `DbLive.xunit -> Serilog.Sinks.XUnit -> xunit.extensibility.core (>= 2.9.2)`, at the same depth as the pin of `xunit.core`. 0099-06-01 removed `Serilog.Sinks.XUnit`, and with it the error; its Notes say the direct dependency "still sets the minimum xunit of its users", which was not checked by a restore.

For xUnit v3 no dependency gives the error: `xunit.v3.runner.inproc.console` 3.0.0, which pins `xunit.v3.extensibility.core` at the same depth as `xunit.v3.core` 2.x does, gave `NU1107` through a `ProjectReference` to `DbLive.xunit.v3`, but not through the package (verified, Notes of 0099-06-02).

For xUnit v2 this is a regression against 2.0.0, which had the error through `Serilog.Sinks.XUnit`; 0099-06-01 is not released yet and goes to the same release as this task (0099-06, Notes). The release note of 0096-117 (2.0.0) promised the error.

## Where
- `src/DbLive.xunit/DbLive.xunit.csproj`, `src/DbLive.xunit.v3/DbLive.xunit.v3.csproj`, `src/Directory.Packages.props`
- `docs/llms-full.txt` §13 and §13.4, `docs/unit-testing/index.md`

## Fix
- [ ] Which way? (a) A `buildTransitive` targets file in each package that fails the build when the xunit (v2) or `xunit.v3` of the project is below the minimum, with a message that names the package to update. It needs the resolved version of a package that the user's xunit pins and DbLive does not: for example `NuGetPackageVersion` of the reference from `xunit.assert` / `xunit.v3.assert`, which a project without the assertions does not have. (b) Keep the warning and say in the docs what it means and how to fix it (done for xUnit v3 in 0099-06-02). Proposed: (b); a test project on an old xunit is a one-time setup error that the warning names, and (a) is code in every user build for it. Maintainer, 2026-11-29 (chat): (b) for `DbLive.xunit.v3`, done in 0099-06-02; `DbLive.xunit` is still open.

## Docs to update
- `docs/llms-full.txt` §13 (the `NU1107` of xUnit v2)
- `docs/unit-testing/index.md` ("Running tests in Visual Studio and CI")

## Done when
- [ ] Decided and done for both packages
- [ ] Docs updated

## Notes
- **Verified 2026-11-29**, the packages of this branch from a local feed (`0.0.1-pkgtest.*`). A project with `DbLive.xunit` and `xunit` 2.4.2: restore with two `NU1608` (`xunit.core 2.4.2 requires xunit.extensibility.core (= 2.4.2)` and `... xunit.extensibility.execution (= 2.4.2)`), no error; `dotnet test` not run. An executable project with `DbLive.xunit.v3`, `xunit.v3` 2.0.3, `Microsoft.NET.Test.Sdk` and `xunit.runner.visualstudio` 3.1.5 and one `[Fact]`: restore with `NU1608`, build passes, `dotnet test` prints "No test is available" and exits with 0; the executable itself runs the test.
