---
type: chore
priority: medium
created: 2026-12-25
breaking: true
---
# Remove the package DbLive.xunit (xUnit v2)

## Problem
`DbLive.xunit` is the adapter for xUnit v2. nuget.org marks `xunit` as deprecated (Legacy): "This package will only be updated for security issues. All future feature work has moved onto v3." Its last version, 2.9.3, is of 2025-01-08. `DbLive.xunit.v3` does the same for xUnit v3, and the docs and the template lead with it (0099-06).

Decision of the maintainer, 2026-12-25 (chat): remove `DbLive.xunit`, everything is on xUnit v3. This replaces the decision of the same day in 0099-06 that the package stays as it is. It goes into 3.0.0, which is a major version anyway; the next chance would be 4.0.0.

## Fix
After 0099-13 and 0099-14: until then the test projects and the demos use the package.

- [ ] Delete `src/DbLive.xunit` and its entry in `src/DbLive.sln`, and `xunit.extensibility.execution` in `src/Directory.Packages.props`.
- [ ] `.github/workflows/cicd.yml`: the step "Create DbLive.xunit package".
- [ ] `.github/scripts/package-tests.cs`: the project `Fixtures` compiles the four fixture builders with `DbLive.xunit`; compile them with `DbLive.xunit.v3`, in one project with `FixturesV3`.
- [ ] The message of `ScriptsNotEmbeddedException` names `DbLive.xunit` as a package that brings `DbLive`: name `DbLive.xunit.v3`.
- [ ] Comments in `src/DbLive`: `buildTransitive/DbLive.props`, `Adapter/IDbLiveDA.cs`, `Common/WriteLineSink.cs`, `DbLive.cs`, `Testing/DbLiveDeploymentTest.cs`, `Testing/DbLiveTestDatabase.cs`. The namespace `DbLive.xunit` stays, it is the one of `DbLive.xunit.v3`.
- [ ] Correct the release notes of `done/0099-06-test-frameworks.md` ("`DbLive.xunit` stays as it is"), `done/0099-06-01-testing-core.md` ("`DbLive.xunit` is built on these types; ...") and `done/0099-06-02-xunit-v3.md` (the package next to `DbLive.xunit`; its steps to move a test project belong to the note of this task).
- [ ] `tasks/ideas/dotnet-11.md` and `tasks/ideas/database-options-step.md` name the package.
- [ ] After the release, by the maintainer on nuget.org: deprecate `DbLive.xunit` (Legacy) with `DbLive.xunit.v3` as the alternative.

What a user of `DbLive.xunit` does, for the release note and the docs:
- moves the test project with the SQL tests to xUnit v3 (the steps are in the release note of 0099-06-02). Other test projects of the solution can stay on xUnit v2: with `xunit.v3.mtp-off` both run in one `dotnet test`, as in this repository until now;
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
- [ ] The solution, CI and the package tests have no xUnit v2
- [ ] `git grep -P "DbLive\.xunit(?!\.v3)"` finds only the namespace, the note for those who come from the package, and closed tasks
- [ ] Docs updated, `mkdocs build --strict` passes
- [ ] `dotnet run .github/scripts/release-notes.cs` shows no note that offers `DbLive.xunit`

## Notes
- The arguments against, from the chat: the package is small (about 400 lines) and works, and many projects are still on xUnit v2. For the removal: DbLive has no users yet besides the maintainer, and the package alone would keep a test project on xUnit v2 in the solution.
- `release-notes.cs` already treats a deleted `PublicAPI.Shipped.txt` as removed symbols, so the PR check asks for a major version by itself.
