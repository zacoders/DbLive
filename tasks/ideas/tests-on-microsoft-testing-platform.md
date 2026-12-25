---
created: 2026-12-25
---
# Run the tests of this repository on Microsoft.Testing.Platform

## Idea
Move the test projects of `src/DbLive.sln` from VSTest, the default mode of `dotnet test`, to Microsoft.Testing.Platform (MTP): `xunit.v3` in place of `xunit.v3.mtp-off`.

Maintainer, 2026-12-25 (chat): keep it as an idea, with the conditions below. Do not start it before one of them is met.

## When to take it up
One of these is enough:

- xUnit stops releasing `xunit.v3.mtp-off`, or the .NET SDK drops the VSTest mode of `dotnet test`.
- The tests need something that only MTP has.
- The template and the docs move to MTP. Then the tests move with them.

## Why not now
- The tests and the demos run as the projects of the users do: `xunit.v3.mtp-off` and a plain `dotnet test`, as in the template and the docs. On MTP only `package-tests` would still check that way, on the 3 tests of the template for each provider.
- `DemoMSSQL.MSTest.Tests` is the test of the MSTest recipe of the docs, "as a user writes it". MTP needs two properties in it that the recipe does not have.
- The gain is small: exit code 8 when a filter finds no test (VSTest exits with 0), and reports in HTML, JUnit and other formats, which nobody uses here.

## What it takes
Verified 2026-12-25 on a copy of the repository, `xunit.v3` 4.0.3, except the items marked "not tried":

- `xunit.v3` in place of `xunit.v3.mtp-off` in the 7 test projects and in `src/Directory.Packages.props`. This alone breaks `dotnet test` on the .NET 10 and 11 SDK: `Testing with VSTest target is no longer supported by Microsoft.Testing.Platform on .NET 10 SDK and later`.
- `global.json` in the root of the repository: `{ "test": { "runner": "Microsoft.Testing.Platform" } }`. It is searched from the current folder upwards, so `dotnet test` started above it fails with the same error.
- `<OutputType>Exe</OutputType>` and `<EnableMSTestRunner>true</EnableMSTestRunner>` in `DemoMSSQL.MSTest.Tests`. All test projects of the solution must be on MTP: with one on VSTest, `dotnet test` runs none of them.
- `.github/scripts/package-tests/Dotnet.cs`: start `dotnet test` of the template in the folder of the template. It starts in the root of the repository now and would take the new `global.json`, while the template is on VSTest (not tried).
- A replacement for `coverlet.collector`, which is for VSTest (not tried). CI does not use it.

With these changes, `package-tests` and coverage aside:

- The `dotnet test` command of `.github/workflows/cicd.yml` works as it is, with `--filter "Category!=LocalOnly"`: 1385 tests pass on the .NET 10 SDK, with SQL Server and PostgreSQL in Docker. The same number as on VSTest.
- `--logger trx` fails; the option of xUnit is `--report-xunit-trx`.
- One project at a time, if it is ever needed: `--max-parallel-test-modules 1` in place of `-m:1`. CI runs the projects in parallel (`tasks/done/0099-14-01-ci-tests-not-one-at-a-time.md`). The option is accepted; a run one at a time was not measured.
- A filter that finds no test in one of the projects gives exit code 8 for the whole solution, also when it finds the test in another project (seen with `--list-tests`). To run one test, name its project.

Not checked: the Test Explorer of Visual Studio.

## The users
The move of the tests alone changes nothing for them: `DbLive.xunit.v3` depends on `xunit.v3.extensibility.core` only and works in both modes.

The template and the docs are a separate decision. With `xunit.v3` in them, a user who adds the SQL tests to a solution with test projects on VSTest must move all of these to MTP, and an xUnit v2 project cannot move. `dotnet new xunit` still creates xUnit v2 on the .NET 10 and 11 SDK. `docs/unit-testing/index.md` says that such projects can stay as they are, because of `xunit.v3.mtp-off`.

## Considered
`xunit.v3` with `<IsTestingPlatformApplication>false</IsTestingPlatformApplication>` works in VSTest mode (verified on `DbLive.xunit.v3.Tests`, .NET 11 SDK). It gives the same as `xunit.v3.mtp-off`, less visibly.

## See also
- `tasks/done/0099-06-02-xunit-v3.md`: `DbLive.xunit.v3` on VSTest and on MTP
- `tasks/done/0099-14-test-projects-on-xunit-v3.md`: the test projects on `xunit.v3.mtp-off`
