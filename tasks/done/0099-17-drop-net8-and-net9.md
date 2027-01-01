---
type: chore
priority: medium
created: 2026-12-25
closed: 2026-12-25
breaking: true
---
# Drop net8.0 and net9.0

## Release note
**The packages need .NET 10 or later.** They target `net10.0` only: the support of .NET 8 and .NET 9 ended on 2026-11-10. The last DbLive version for .NET 8 and .NET 9 is 2.0.0.

To upgrade, install the .NET 10 SDK, also in CI, and set `<TargetFramework>net10.0</TargetFramework>` in every project that references a DbLive package or the SQL project: the SQL project, its deployer, the test project. An application that only calls the database can stay on its .NET version. A project left on `net8.0` or `net9.0` fails to restore, with `NU1202` (`Package DbLive.MSSQL ... is not compatible with net8.0`) or, when it references the SQL project, with `NU1201`.

Or stay on 2.0.0. With `DbLive.MSSQL` on .NET 8 or .NET 9 then reference `System.Security.Cryptography.Pkcs` 10.0.16 or later in the project: the version that 2.0.0 brings depends on a package with a known vulnerability (`Microsoft.Bcl.Cryptography` 10.0.14, GHSA-jhxf-6qff-p2jg).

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
- [x] The packages and `DbLive.Console` on `net10.0`
- [x] The test projects and the demos on `net10.0`
- [x] `Microsoft.Extensions.Logging.Abstractions` 10.0.0, the version that Npgsql 10 brings on .NET 10, and its comment
- [x] Comments that compare the target frameworks: `EnumSettingConverter`, `TimeSpanSettingConverter`, `SettingsTools.CheckNoNulls` ("RespectNullableAnnotations is not on net8.0") and the tests of the two converters. The converters and the check stay: they reject more than the ones of .NET do.
- [x] Correct the release notes of `done/0099-07-01-vulnerable-bcl-cryptography.md` (projects for .NET 8 and .NET 9) and `done/0099-07-microsoft-extensions-logging.md` (`Microsoft.Extensions.Logging.Abstractions` 8.0.0 or later)
- [x] What a project on `net8.0` gets when it updates to 3.0.0: the error goes to the release note. `NU1202`, verified.

What a user does, for the release note: the SQL project, its deployer and the test project move to `net10.0`, with the .NET 10 SDK. An application that only calls the database can stay on its .NET version. Or stay on DbLive 2.0.0, the last version for .NET 8 and .NET 9.

Open question:
- [x] `Npgsql` 11 and `Microsoft.Data.SqlClient` 7 or 8 in this release too? Maintainer, 2026-12-25: no, `Npgsql` 10 and `SqlClient` 6.1 stay in 3.0.0. The versions were tested first, see the Notes. DbLive does not work with `Npgsql` 11 yet: `0099-17-02-npgsql-11.md`.

## Docs to update
- `docs/llms-full.txt` §2 ("Target frameworks"), §9.1 (`TimeSpan` format: "the same on every target framework"), §13 (`xunit.v3` older than 3.0.0: "On the .NET 8 SDK the restore fails with `NU1107`")
- `docs/index.md` ("Requirements": .NET 8, 9 or 10), `README.md` (the target frameworks)
- `docs/unit-testing/index.md` (the same `NU1107` on the .NET 8 SDK)
- `tasks/ideas/dotnet-11.md`: what is left of it

## Done when
- [x] `git grep -nE "net8\.0|net9\.0" -- src docs README.md` finds nothing that is still a target
- [x] The solution and `package-tests.cs` with the packed packages pass
- [x] Docs updated, `mkdocs build --strict` passes

## Notes
- 2026-12-25, checked in a copy of the repository with every project on `net10.0` (verified): the solution builds without warnings, also with `Microsoft.Extensions.Logging.Abstractions` 10.0.0. One test failed, because of a bug of DbLive on .NET 9 and later, fixed since: `done/0099-17-01-array-with-null-text-on-net9.md`. The other tests pass, with the databases in Docker; `package-tests.cs` was not run.
- A project on `net8.0` or `net9.0` that updates fails to restore (verified with the packed `DbLive.PostgreSQL`): `error NU1202: Package DbLive.PostgreSQL 3.0.0 is not compatible with net8.0 (.NETCoreApp,Version=v8.0). Package DbLive.PostgreSQL 3.0.0 supports: net10.0 (.NETCoreApp,Version=v10.0)`. A project on `net11.0` restores.
- Adding `net11.0` is not a breaking change and is not part of this task: `tasks/ideas/dotnet-11.md`. An application on .NET 11 takes the `net10.0` build.
- 2026-12-25, verified with the packed packages: `DbLive.MSSQL` on `net8.0` and `net9.0` fails with `NU1202`, a `net8.0` project that references a `net10.0` SQL project with `NU1201`; `net10.0` and `net11.0` restore.
- `DbLive.MSSQL` 2.0.0 on `net10.0` brings `Microsoft.Extensions.Logging.Abstractions` 9.0.11, now it is 10.0.0. A project that references 9.0.11 itself fails with `NU1605` (verified), so the release note of 0099-07 says to raise it.
- `DbLive.MSSQL` 2.0.0 on `net8.0` restores with `NU1903` (`NuGetAuditMode=all`). With a reference to `System.Security.Cryptography.Pkcs` 10.0.16 in the project the warning is gone, on `net8.0` and `net9.0` (verified). The release note recommends it to those who stay on 2.0.0.
- 2026-12-25, the newer drivers in a copy of the repository (verified), for the decision above:
  - `SqlClient` 7.1.2 and 8.0.0: all 244 tests of `DbLive.MSSQL.Tests` pass, so a project can reference them itself. 6.1 is the LTS version, supported until 2028-08-14; 7.1 until 2027-02-26 (Microsoft's support table). Since 7.0 the login with Entra ID needs the package `Microsoft.Data.SqlClient.Extensions.Azure`. 8.0.0 brings `Microsoft.Bcl.Cryptography` 10.0.15, which is vulnerable: the restore of the solution fails with `NU1903`, and the tests ran with `NuGetAudit=false`.
  - `Npgsql` 11.0.0: 10 of the 148 tests of `DbLive.PostgreSQL.Tests` fail. So the reason first given for this answer, that a project can reference a newer driver itself, does not hold for `Npgsql` 11.

## Result
- The seven projects with `<TargetFrameworks>` and the 13 test and demo projects have `<TargetFramework>net10.0</TargetFramework>`. `Microsoft.Extensions.Logging.Abstractions` is 10.0.0. No code changed, only comments, also in `RowValueText` and its test in `SqlTestResultSetTests`.
- Docs: `docs/llms-full.txt` §2, §9.1, §13, `docs/index.md`, `docs/unit-testing/index.md`, `README.md`. In `Development.md` the sentence about one pair of PublicAPI files for all target frameworks is gone. In §9.1 what DbLive 1.5 did on .NET 8 and .NET 9 stays: it is for an upgrade from 1.5.
- Release notes corrected: 0099-07-01, 0099-07, and 0099-17-01 (its title said "also on .NET 9 and later"). `tasks/ideas/dotnet-11.md` has what is left of it.
- Verified on 2026-12-25 in a copy, with the steps of CI on SDK 10.0.303: the Release build has no warnings, all 1400 tests pass (without `LocalOnly`, as in CI), with the databases in Docker, and `package-tests.cs` passes with the packed packages. The solution builds without warnings on SDK 11.0.101 too. `mkdocs build --strict` passes.
