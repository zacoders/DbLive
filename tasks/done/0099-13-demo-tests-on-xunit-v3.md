---
type: chore
priority: medium
created: 2026-12-25
closed: 2026-12-25
---
# Demo tests on xUnit v3, out of DbLive.xunit.v3.Tests

## Release note
None. Demo and test projects only.

## Problem
`src/DbLive.xunit.v3.Tests` mixes two things:
- the tests of the package `DbLive.xunit.v3`, on substitutes: 24 tests, no Docker;
- `Demo/`: the SQL tests and the deployment test of DemoMSSQL on SQL Server in Docker, "as a user of DbLive.xunit.v3 writes them". They are not quite that: they have no `using DbLive.xunit;` (their namespace `DbLive.xunit.v3.Tests.Demo` finds the types), and the project sees the internals of `DbLive`.

The demo test projects themselves (`DemoMSSQL.Tests`, `Demo.PostgreSQL.Chinook.Tests`, `AdventureWorks.Tests`) are on xUnit v2. The docs and the template lead with xUnit v3 (0099-06), but no demo in `docs/examples/index.md` shows it.

`DbLive.xunit` is removed in 0099-15, so the demos have to leave xUnit v2 anyway.

## Fix
The three demo test projects move to xUnit v3. `DemoMSSQL.Tests` then runs what `DbLive.xunit.v3.Tests/Demo` runs, so that folder is deleted and no new project is needed.

- [x] The three projects: `xunit.v3.mtp-off` in place of `xunit` and `xunit.analyzers` (xUnit v3 brings its analyzers), `DbLive.xunit.v3` in place of `DbLive.xunit`, `<OutputType>Exe</OutputType>`; in the code no `using Xunit.Abstractions;` and no `(TestFixture = typeof(...))`. `AdventureWorks.Tests/DeploymentTests.cs` needs `using Xunit;`.
- [x] Delete `src/DbLive.xunit.v3.Tests/Demo` and the reference to `DbLive.Testcontainers.MSSQL`. The check that the log is in the output of the test (`" INF] "`) goes too: `DbLiveDeploymentTestTests.RunAsync_TheLogOfDbLiveGoesToWriteLine` and `LogToXUnitOutput_WritesTheLogToTheOutputOfTheTest` cover it.
- [x] Keep `src/DbLive.xunit.v3.Tests/Scripts` and the references to `DemoMSSQL` and `DemoMSSQLEmpty`: they are the data of `SqlFactDiscovererTests`. `Scripts` makes the test assembly a SQL project without the `ProjectDir` metadata, which no demo is. Say so in the comments of the `.csproj`.

## Docs to update
- `docs/examples/index.md` (the row of `DemoMSSQL.Tests`: "on xUnit v2")
- `docs/llms.txt` ("Examples")
- `README.md` ("Demo and examples")

## Done when
- [x] The three demo test projects run on xUnit v3 with the same tests as before
- [x] `DbLive.xunit.v3.Tests` runs without Docker
- [x] Docs updated

## Notes
- Maintainer, 2026-12-25 (chat): the tests of the package and the tests of DemoMSSQL are two things and should be apart; everything moves to xUnit v3.
- Until 0099-15 removes it, `DbLive.xunit` has no end-to-end tests after this task: the demos were those (0099-06, Notes). Both go into one release.
- Before the change the first run of `AdventureWorks.Tests` failed: the container of Testcontainers (Ryuk) did not start on the machine. It passed when it ran again; the tests and DbLive are not the cause.
- **Trial (verified 2026-12-25, on a copy of the repository).** With the changes above and no others the demos build and pass in Docker: `DemoMSSQL.Tests` 15 tests, `Demo.PostgreSQL.Chinook.Tests` 9, `AdventureWorks.Tests` 4 (`Category!=LocalOnly`). The 24 tests of `DbLive.xunit.v3.Tests` outside `Demo/` pass in 0.2 seconds.

## Result
- `DemoMSSQL.Tests`, `Demo.PostgreSQL.Chinook.Tests` and `AdventureWorks.Tests` are on xUnit v3 with `DbLive.xunit.v3`, changed as under "Fix" and nothing else.
- `src/DbLive.xunit.v3.Tests/Demo` and the reference to `DbLive.Testcontainers.MSSQL` are deleted; the comments of the `.csproj` say what `Scripts` and the two demos are there for. The comment of `xunit.v3.mtp-off` in `src/Directory.Packages.props` names the demos too.
- Tests (`Category!=LocalOnly`), the same names before and after: `DemoMSSQL.Tests` 15, `Demo.PostgreSQL.Chinook.Tests` 9, `AdventureWorks.Tests` 4. The log of DbLive is in their output. `DbLive.xunit.v3.Tests`: 24 of 39 stay, the other 15 were those of `Demo/`; they pass in 0.2 seconds with a `DOCKER_HOST` that does not answer.
- Not run: the `LocalOnly` tests, which need a local server (they build and are discovered), and the Test Explorer of Visual Studio.
- xUnit v2 is left in `DbLive.Tests`, `DbLive.Tests.Common`, `DbLive.MSSQL.Tests` and `DbLive.PostgreSQL.Tests` (0099-14), and in `DbLive.xunit` itself (0099-15).
