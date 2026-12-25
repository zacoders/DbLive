---
type: chore
priority: medium
created: 2026-12-25
closed: 2026-12-25
breaking: true
---
# Remove the package DbLive.xunit (xUnit v2)

## Release note
**The package `DbLive.xunit` for xUnit v2 is removed. The SQL tests run on xUnit v3, with `DbLive.xunit.v3`.** xUnit v2 gets security fixes only. The last version of `DbLive.xunit` is 2.0.0. Do not keep it next to the other DbLive packages of this version: the project restores and builds without a warning, and every test of the package fails with `System.MethodAccessException`.

To upgrade, move the test project with the SQL tests to xUnit v3. Your other test projects can stay on xUnit v2: with `xunit.v3.mtp-off` both run in one `dotnet test`.
- In the `.csproj`: replace the package `xunit` with `xunit.v3.mtp-off` and `DbLive.xunit` with `DbLive.xunit.v3`, and set `<OutputType>Exe</OutputType>`.
- In the code: remove `(TestFixture = typeof(...))` from `[SqlFact]` and `using Xunit.Abstractions;`. The names of the types and the namespace `DbLive.xunit` are the same.
- When your tests use the sink `Serilog.Sinks.XUnit`, which `DbLive.xunit` brought: it is for xUnit v2. Use `LogToXUnitOutput(output)` or `LogTo(output.WriteLine)` instead.

Or stay on xUnit v2: remove `DbLive.xunit` and use the types of `DbLive.Testing` in test classes of your own. Both ways: https://zacoders.github.io/DbLive/unit-testing/#coming-from-dblivexunit-xunit-v2

## Problem
`DbLive.xunit` is the adapter for xUnit v2. nuget.org marks `xunit` as deprecated (Legacy): "This package will only be updated for security issues. All future feature work has moved onto v3." Its last version, 2.9.3, is of 2025-01-08. `DbLive.xunit.v3` does the same for xUnit v3, and the docs and the template lead with it (0099-06).

Decision of the maintainer, 2026-12-25 (chat): remove `DbLive.xunit`, everything is on xUnit v3. This replaces the decision of the same day in 0099-06 that the package stays as it is. It goes into 3.0.0, which is a major version anyway; the next chance would be 4.0.0.

## Fix
After 0099-13 and 0099-14: until then the test projects and the demos use the package.

- [x] Delete `src/DbLive.xunit` and its entry in `src/DbLive.sln`, and `xunit.extensibility.execution` in `src/Directory.Packages.props`.
- [x] `.github/workflows/cicd.yml`: the step "Create DbLive.xunit package".
- [x] `.github/scripts/package-tests.cs`: the project `Fixtures` compiles the four fixture builders with `DbLive.xunit`; compile them with `DbLive.xunit.v3`, in one project with `FixturesV3`.
- [x] The message of `ScriptsNotEmbeddedException` names `DbLive.xunit` as a package that brings `DbLive`: name `DbLive.xunit.v3`.
- [x] Comments in `src/DbLive`: `buildTransitive/DbLive.props`, `Adapter/IDbLiveDA.cs`, `Common/WriteLineSink.cs`, `DbLive.cs`, `Testing/DbLiveDeploymentTest.cs`, `Testing/DbLiveTestDatabase.cs`. The namespace `DbLive.xunit` stays, it is the one of `DbLive.xunit.v3`.
- [x] Correct the release notes of `done/0099-06-test-frameworks.md` ("`DbLive.xunit` stays as it is"), `done/0099-06-01-testing-core.md` ("`DbLive.xunit` is built on these types; ...") and `done/0099-06-02-xunit-v3.md` (the package next to `DbLive.xunit`; its steps to move a test project belong to the note of this task).
- [x] `tasks/ideas/dotnet-11.md` and `tasks/ideas/database-options-step.md` name the package.
- [x] "After a release" in `Development.md`: the maintainer deprecates `DbLive.xunit` on nuget.org (Legacy) with `DbLive.xunit.v3` as the alternative.

What a user of `DbLive.xunit` does, for the release note and the docs:
- moves the test project with the SQL tests to xUnit v3 (the steps are in the release note of this task). Other test projects of the solution can stay on xUnit v2: with `xunit.v3.mtp-off` both run in one `dotnet test`, as in this repository until now;
- or stays on xUnit v2 and calls the types of `DbLive.Testing` itself (`docs/llms-full.txt` §8.2), as on NUnit.

Open question:
- [x] Does the package keep the name `DbLive.xunit.v3`? It was not released yet, so 3.0.0 is the last chance to change it. The other way: `DbLive.xunit` 3.0.0 becomes the adapter for xUnit v3, one name without a suffix that matches the namespace. Then an update of the version in an xUnit v2 project mixes xUnit v2 and v3 in it, instead of failing because there is no such version. Maintainer, 2026-12-25 (chat): keep `DbLive.xunit.v3`, as xUnit itself did with `xunit.v3`.

## Docs to update
- `docs/llms-full.txt` §0 (rule 10), §2, §3.1, §3.2, §8.2, §11, §11.1, §11.6, §13 (§13.4 becomes a short "Coming from `DbLive.xunit`"), §18.1, §19
- `docs/llms.txt`
- `docs/unit-testing/index.md` (the section "xUnit v2" and the links to it), `docs/unit-testing/deployment-tests.md`
- `docs/index.md` (the table of packages), `docs/versioning.md` (the lists of packages), `docs/project/index.md`, `docs/deployment/index.md`
- `README.md`, `Development.md` ("The public API", "Releases": the lists and the number of packages)
- the READMEs of `DbLive`, `DbLive.MSSQL`, `DbLive.PostgreSQL`, `DbLive.xunit.v3`

What the docs say about `dotnet new xunit`, which creates an xUnit v2 project, stays.

## Done when
- [x] The solution, CI and the package tests have no xUnit v2
- [x] `git grep -P "DbLive\.xunit(?!\.v3)"` finds only the namespace, the note for those who come from the package, and closed tasks
- [x] Docs updated, `mkdocs build --strict` passes
- [x] `dotnet run .github/scripts/release-notes.cs` shows no note that offers `DbLive.xunit`

## Notes
- The arguments against, from the chat: the package is small (about 400 lines) and works, and many projects are still on xUnit v2. For the removal: DbLive has no users yet besides the maintainer, and the package alone would keep a test project on xUnit v2 in the solution.
- `release-notes.cs` already treats a deleted `PublicAPI.Shipped.txt` as removed symbols, so the PR check asks for a major version by itself.
- **`DbLive.xunit` 2.0.0 next to DbLive 3.0.0 fails at run time only** (verified with the packed packages and `DbLive.xunit` 2.0.0 from nuget.org, .NET 10 SDK). It depends on `DbLive >= 2.0.0`, so the restore takes 3.0.0 without a warning, and it calls internals of `DbLive` that 3.0.0 no longer opens to it (`InternalsVisibleTo`): `[SqlFact]` gives one failing test, "Exception during discovery", `[SqlDeployFact]` fails, both with `MethodAccessException`. An update of all DbLive packages that skips the one without a new version ends there, so the release note and the docs say it. `DbLive.xunit` 3.0.0 gives `NU1102`.
- **Both ways of the release note work** (verified the same way): a project on `DbLive.xunit` 2.0.0 moved to xUnit v3 with only the steps of the note, and a project on xUnit v2 with the types of `DbLive.Testing`. Both in one solution pass in one `dotnet test`, 3 tests each on PostgreSQL.

## Result
- `src/DbLive.xunit` is deleted, with its entries in `src/DbLive.sln`, `src/Directory.Packages.props` and `cicd.yml`. Seven packages are published now, six with a C# API. No project of the solution references xUnit v2.
- `package-tests.cs`: one project `Fixtures` compiles the four fixture builders, a `[SqlFact]` class and a deployment test with `DbLive.xunit.v3`.
- The message of `ScriptsNotEmbeddedException` and the comments in `src/DbLive` name `DbLive.xunit.v3`, or `DbLive.Testing` where the types there do the work.
- Docs: §13.4 of `docs/llms-full.txt` and "Coming from DbLive.xunit (xUnit v2)" in `docs/unit-testing/index.md` say how to move and how to stay on xUnit v2. `docs/llms-full.txt` no longer tells an agent to keep the xUnit version of a test project, but to put the SQL tests into a project of their own on xUnit v3.
- The release notes of 0099-06, 0099-06-01 and 0099-06-02 are corrected.
- Tests (`Category!=LocalOnly`), all pass: the solution, 1385 tests in 8 projects, as before; `package-tests.cs` on the packed packages, with the solutions of the template; `mkdocs build --strict`.
- Left for the maintainer after the release: `DbLive.xunit` deprecated on nuget.org ("After a release" in `Development.md`).
