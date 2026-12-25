---
type: chore
priority: medium
created: 2026-12-25
breaking: true
---
# Drop net8.0 and net9.0

## Goal
The packages target `net10.0` only. The tests and the demos run on `net10.0` too, so they test the build that the users get.

Decision of the maintainer, 2026-12-25 (chat): in 3.0.0. This replaces the decision of 2026-11-26 in `tasks/ideas/dotnet-11.md` to keep both for now.

## Problem
- The support of .NET 8 and .NET 9 ended on 2026-11-10.
- Dropping a .NET version is a breaking change (`docs/versioning.md`), so after 3.0.0 the next chance is 4.0.0.
- The dependencies leave them. Read in the nuspec files on nuget.org on 2026-12-25: `Npgsql` 11.0.0 (2026-11-20) has `net10.0` only; `Microsoft.Data.SqlClient` 8.0.0 (2026-11-26) and `Microsoft.Extensions.*` 11.0.1 have no `net8.0` and `net9.0` builds, only `netstandard2.0` for them. Nothing forces the change now: the versions that DbLive references support all three.
- The test projects and the demos target `net8.0` only, so no test of the solution runs the `net10.0` build of the packages. Only `package-tests.cs` does, with the template.

## Where
- `<TargetFrameworks>net8.0;net9.0;net10.0</TargetFrameworks>`: `DbLive`, `DbLive.MSSQL`, `DbLive.PostgreSQL`, `DbLive.xunit.v3`, `DbLive.Testcontainers.MSSQL`, `DbLive.Testcontainers.PostgreSQL`, `DbLive.Console`
- `<TargetFramework>net8.0</TargetFramework>`: the test projects `DbLive.Tests`, `DbLive.Tests.Common`, `DbLive.MSSQL.Tests`, `DbLive.PostgreSQL.Tests`, `DbLive.xunit.v3.Tests`, and the 8 projects under `src/Demo`
- `src/Directory.Packages.props`: `Microsoft.Extensions.Logging.Abstractions` 8.0.0 is "the lowest that Npgsql 10 brings on .NET 8"

The template is on `net10.0` already. The code has no `#if` for a target framework. CI installs the .NET 10 SDK, no change there.

## Fix
- [ ] The packages and `DbLive.Console` on `net10.0`
- [ ] The test projects and the demos on `net10.0`
- [ ] `Microsoft.Extensions.Logging.Abstractions` 10.0.0, the version that Npgsql 10 brings on .NET 10, and its comment
- [ ] Comments that compare the target frameworks: `EnumSettingConverter`, `TimeSpanSettingConverter`, `SettingsTools.CheckNoNulls` ("RespectNullableAnnotations is not on net8.0") and the tests of the two converters. The converters and the check stay: they reject more than the ones of .NET do.
- [ ] Correct the release notes of `done/0099-07-01-vulnerable-bcl-cryptography.md` (projects for .NET 8 and .NET 9) and `done/0099-07-microsoft-extensions-logging.md` (`Microsoft.Extensions.Logging.Abstractions` 8.0.0 or later)
- [ ] What a project on `net8.0` gets when it updates to 3.0.0: the error goes to the release note. Expected `NU1202`, not verified.

What a user does, for the release note: the SQL project, its deployer and the test project move to `net10.0`, with the .NET 10 SDK. An application that only calls the database can stay on its .NET version. Or stay on DbLive 2.0.0, the last version for .NET 8 and .NET 9.

Open question:
- [ ] `Npgsql` 11 and `Microsoft.Data.SqlClient` 7 or 8 in this release too? Proposed: no. A project can reference a newer driver itself, and a new major version of a driver needs a check of its own (`SqlClient` 6.1.5 broke the transaction check, 0099-07-02).

## Docs to update
- `docs/llms-full.txt` §2 ("Target frameworks"), §9.1 (`TimeSpan` format: "the same on every target framework"), §13 (`xunit.v3` older than 3.0.0: "On the .NET 8 SDK the restore fails with `NU1107`")
- `docs/index.md` ("Requirements": .NET 8, 9 or 10), `README.md` (the target frameworks)
- `docs/unit-testing/index.md` (the same `NU1107` on the .NET 8 SDK)
- `tasks/ideas/dotnet-11.md`: what is left of it

## Done when
- [ ] `git grep -nE "net8\.0|net9\.0" -- src docs README.md` finds nothing that is still a target
- [ ] The solution and `package-tests.cs` with the packed packages pass
- [ ] Docs updated, `mkdocs build --strict` passes

## Notes
- 2026-12-25, checked in a copy of the repository with every project on `net10.0` (verified): the solution builds without warnings, also with `Microsoft.Extensions.Logging.Abstractions` 10.0.0. One test failed, because of a bug of DbLive on .NET 9 and later, fixed since: `done/0099-17-01-array-with-null-text-on-net9.md`. The other tests pass, with the databases in Docker; `package-tests.cs` was not run.
- A project on `net8.0` or `net9.0` that updates fails to restore (verified with the packed `DbLive.PostgreSQL`): `error NU1202: Package DbLive.PostgreSQL 3.0.0 is not compatible with net8.0 (.NETCoreApp,Version=v8.0). Package DbLive.PostgreSQL 3.0.0 supports: net10.0 (.NETCoreApp,Version=v10.0)`. A project on `net11.0` restores.
- Adding `net11.0` is not a breaking change and is not part of this task: `tasks/ideas/dotnet-11.md`. An application on .NET 11 takes the `net10.0` build.
