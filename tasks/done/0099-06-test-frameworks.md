---
type: feature
priority: medium
created: 2026-11-29
closed: 2026-12-25
---
# SQL tests on xUnit v3 and MSTest

## Release note
`dotnet new dblive` creates an xUnit v3 test project (`DbLive.xunit.v3`), and the docs show xUnit v3. The template does not change projects that exist; for a test project on `DbLive.xunit` (xUnit v2) see "The package `DbLive.xunit` for xUnit v2 is removed".

## Goal
A user of another test framework gets what a user of xUnit v2 gets from `DbLive.xunit`. First a core without a test framework in `DbLive`, then adapters over it: xUnit v3 and MSTest. NUnit and TUnit are done if a user needs them (maintainer, 2026-12-24).

Decision of the maintainer, 2026-11-29: build the core first, then support MSTest and xUnit v3 next to xUnit v2 (`DbLive.xunit`, xunit 2.9) if that is not hard. NUnit and TUnit are optional and are done only if they are simple. This decision takes up the idea `tasks/ideas/tests-without-xunit-v2.md` (2026-11-14), which moved here.

## Problem
`DbLive.xunit` supports xUnit v2 only. For other frameworks the docs offer one recipe: a fixture builder and `RunAllTestsAsync` in one test (Section 8.2 of `docs/llms-full.txt`, "Running all tests without xUnit" in `docs/unit-testing/index.md`). Compared with xUnit v2, such a user does not get:

- Every SQL test as its own test case, as `[SqlFact]` gives. One test runs them all, and a failure is one `UnitTestsFailedException` with the list of failed files.
- The deployment test with the schema check. `DeploymentTest.DeployAsync` takes the `ITestOutputHelper` of xUnit v2, and the schema snapshot and its comparison are internal (0096-80).
- A test database that DbLive drops. `DropDbAsync` is internal (0096-81). With a container builder there is nothing to drop. On their own server, the user drops a database with a fixed name with their own SQL before the deployment.
- The DbLive log in the test output. `LogToXUnitOutput` is for xUnit v2 only. `LogTo(Serilog.ILogger)` works with any framework, but it does not write to the output of the test.

xUnit v3 is the current major version of xUnit, and a new solution is likely to use xUnit v3, MSTest or TUnit. Such a solution keeps a separate xUnit v2 test project for the SQL tests, or it gives up a test case per SQL file and the deployment test.

## What an adapter gives
This is what `DbLive.xunit` gives on xUnit v2. Each adapter task checks its framework against this list:

1. Every SQL test file is a test case of its own, named by its relative path (`Tests/Orders/select-order.test.sql`). A new file appears after a build.
2. "Go to source" in the IDE opens the `.sql` file. This is nice to have: the other items matter more.
3. Each test class gets a new database, deployed once before its tests and dropped after them. Test classes run in parallel, each on its own database.
4. The deployment test with the schema check (Section 13.3 of `docs/llms-full.txt`).
5. The DbLive log is in the output of the test.
6. An error of the project found during discovery (`ScriptsNotEmbeddedException`, an invalid `settings.json`) fails `dotnet test` with the exception. It must not end as zero tests and a green run. The same applies to an invalid fixture type (0096-116).

## Plan
1. The core (0099-06-01): public types in `DbLive`, namespace `DbLive.Testing`, with no dependency on a test framework. `DbLive.xunit` becomes a thin adapter over the core. Its public API does not change, and its tests pass unchanged.
2. xUnit v3 (0099-06-02). It is the closest framework to xUnit v2 and the current xUnit. A user of `DbLive.xunit` moves to it in the same way xUnit itself moves from v2 to v3.
3. MSTest (0099-06-03): a recipe in the docs, no package (maintainer, 2026-12-25).
4. NUnit (0099-06-04) and TUnit (0099-06-05): not now, only if a user needs them (maintainer, 2026-12-24).

Each adapter task starts with a spike: a test project on that framework against `src/Demo/DemoMSSQL`, built on the core only and checked against the list above. The spike decides between two forms:

- A recipe in the docs, built on the core. This works when the data-driven tests of the framework give items 1, 3, 4, 5 and 6 with about 20 lines of the user's code.
- A package `DbLive.<Framework>`. This is needed when the framework requires extension code (an attribute, a discoverer), or when the recipe is long enough that users would copy it wrong.

A package costs more than a recipe: PublicAPI files, a README, a test project in CI, a pack step in `.github/workflows/cicd.yml`, and a range of framework versions to follow. A recipe also needs a test: a test project in the repository that follows the recipe as written, as `TestsWithoutXunitRecipeTests` does for the recipe without xUnit. A framework with frequent major releases (TUnit) is better served by a recipe.

Open questions:
- [x] Should the template (`dotnet new dblive`) offer a choice `--test-framework` (xunit2, xunit3, mstest)? Maintainer, 2026-12-25 (chat): no, MSTest is only a recipe.
- [x] The template creates an xUnit v2 test project. Should it switch to xUnit v3? Maintainer, 2026-12-25 (chat): yes. Done with `xunit.v3.mtp-off`, so `dotnet test` works on the .NET 10 SDK without a `global.json` (Notes).
- [x] Once xUnit v3 is done, should the docs keep xUnit v2 (`DbLive.xunit`) as an equal option or call it the old way? Maintainer, 2026-12-25 (chat): the docs show xUnit v3 first. The package `DbLive.xunit` stays as it is, and the docs say what differs on xUnit v2.

## Tasks
- [x] `0099-06-01-testing-core.md`: the core without a test framework, and `DbLive.xunit` over it
- [x] `0099-06-02-xunit-v3.md`: xUnit v3
- [x] `0099-06-03-mstest.md`: MSTest, a recipe in the docs
- [x] `rejected/0099-06-04-nunit.md`: NUnit, done if a user needs it
- [x] `rejected/0099-06-05-tunit.md`: TUnit, done if a user needs it

## Done when
- [x] 0099-06-01, 0099-06-02 and 0099-06-03 closed
- [x] 0099-06-04 and 0099-06-05 closed, or the decision not to do them recorded in them (2026-12-24)
- [x] The template question decided and done (2026-12-25)
- [x] The docs lead with xUnit v3 (2026-12-25)

## Notes
- 2026-11-14 (idea): came up in 0096-81, which made `DropDbAsync` internal. Without xUnit, nothing drops a test database with a random name. A fixture without xUnit for that alone would add a public type in place of `IDbLiveDA` and would cover only part of what such a user does not get.
- 2026-11-26 (idea): an agent played a new user and reviewed the docs (chat with the maintainer). It named xUnit v2 the main technical risk of choosing DbLive for a project that will live for several years. It suggested building the core without a test framework first, with a deployment test that writes to an `Action<string>`, and then an adapter for xUnit v3. This was not a request of a user: DbLive has no users yet besides the maintainer.
- 2026-11-29: the idea became this task (decision of the maintainer, Goal). The open question of the idea "Do users ask for it, and for which frameworks?" is answered by that decision. Its other two questions (the core inside `DbLive` or in a package of its own, the schema check without xUnit) moved to 0099-06-01.
- Maintainer, 2026-11-29 (chat): all the frameworks go to one release: 0099-06-02 and 0099-06-03 (and 0099-06-04, 0099-06-05 if they are done) are implemented before the branch is merged. So the API of the core (0099-06-01) is not released before the adapters use it, and their spikes may change it; such a change corrects the release note of 0099-06-01.
- 2026-11-29: 0099-06-01 closed. The core is `DbLiveTestDatabase`, `DbLiveSqlTests` / `SqlTestInfo`, `DbLiveDeploymentTest` and `LogTo(Action<string>)` in `DbLive`; `DbLive.xunit` is built on them and uses no internals of `DbLive`.
- 2026-11-29: 0099-06-02 built the package `DbLive.xunit.v3` on the core, with no change to the core. For the template question: since 4.0, `xunit.v3` runs on Microsoft.Testing.Platform v2, and on the .NET 10 SDK `dotnet test` in its default VSTest mode fails for such a project (verified). A template on xUnit v3 needs a `global.json` with `{ "test": { "runner": "Microsoft.Testing.Platform" } }` next to the `.slnx`, or `xunit.v3.mtp-off` in place of `xunit.v3`.
- Maintainer, 2026-11-29 (chat): 0099-06-02 closed without its step "Update the template as decided in 0099-06": the template is done here, under "The template question decided and done".
- Maintainer, 2026-12-24 (chat): NUnit and TUnit are not done now. When a user needs one of them, its task moves back from `tasks/rejected/`.
- Maintainer, 2026-12-25 (chat): MSTest stays a recipe in the docs. A package would not give "Go to source" of the `.sql` file either (0099-06-03, Notes), so it adds too little. For the same reason the template gets no `--test-framework`.
- 2026-12-25: the template creates an xUnit v3 test project: `DbLive.xunit.v3`, `xunit.v3.mtp-off` 4.0.3, `<OutputType>Exe</OutputType>`, `[SqlFact]` without a fixture type. `package-tests/Template.cs` expects `DbLive.xunit.v3`. Verified with the packages of this branch: `package-tests.cs` passes for both providers on the .NET 11 SDK, and the solution of the template (SQL Server) passes its 3 tests on the .NET 10 SDK (10.0.303) without a `global.json`.
- 2026-12-25: `dotnet new xunit` creates an xUnit v2 project on the .NET 10 and 11 SDK (verified). For a test project made by hand the docs replace `xunit` with `xunit.v3.mtp-off`: the commands and the code of `docs/unit-testing/index.md` give 3 passing tests on the .NET 10 SDK (verified). Not used: `dotnet new xunit3` needs `dotnet new install xunit.v3.templates` first, references `xunit.v3.mtp-v2` and writes a `global.json`.
- 2026-12-25: docs that now lead with xUnit v3: `docs/llms-full.txt` (§13.1-13.3 on xUnit v3, §13.4 is xUnit v2; §2, §3.2, §8.2, §11.1, §18.1, §19), `docs/llms.txt`, `docs/unit-testing/index.md` (the section "xUnit v3" is now "xUnit v2"), `docs/unit-testing/deployment-tests.md`, `docs/index.md`, `docs/project/index.md`, `docs/deployment/index.md`, `docs/gettingstarted.md`, `README.md`, the READMEs of the packages. The demo test projects stay on xUnit v2: they are the end-to-end tests of `DbLive.xunit`.

## Result
- The core `DbLive.Testing` in `DbLive` (0099-06-01), the package `DbLive.xunit.v3` (0099-06-02), a recipe for MSTest in the docs with a test project in CI (0099-06-03). NUnit and TUnit wait for a user who needs them.
- The template creates an xUnit v3 test project, without an option for the test framework. The docs lead with xUnit v3 and describe xUnit v2 by what differs.
- Tests: `package-tests.cs` creates a solution from the template for each provider and runs its tests; the rest is in the subtasks.
