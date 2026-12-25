---
type: chore
priority: high
created: 2026-12-23
closed: 2026-12-23
---
# Restore fails on a vulnerable Microsoft.Bcl.Cryptography

## Release note
`DbLive.MSSQL` references `Microsoft.Data.SqlClient` 6.1.8 (was 6.1.4) and no longer references `System.Security.Cryptography.Pkcs` itself: `SqlClient` brings a patched version now. `DbLive.MSSQL` 2.0.0 brought `Microsoft.Bcl.Cryptography` 10.0.14 into projects for .NET 8 and .NET 9, which has a known vulnerability (GHSA-jhxf-6qff-p2jg) and which NuGet audit reports as `NU1903`. For a project that stays on 2.0.0 see "The packages need .NET 10 or later".

On Linux and macOS this `SqlClient` checks the certificate of the server against `HostNameInCertificate` and `ServerCertificate`, when the connection string sets them. 6.1.4 could ignore them, so a connection string with a wrong value that worked before fails now: correct the value.

## Problem
Restore fails with `NU1903` (warnings are errors in `Directory.Build.props`), so a clean CI build fails too:

`Package 'Microsoft.Bcl.Cryptography' 10.0.14 has a known high severity vulnerability, https://github.com/advisories/GHSA-jhxf-6qff-p2jg`

The advisory (CVE-2026-128145, denial of service) was published on 2026-12-10. Vulnerable: 10.0.0 to 10.0.15 and 11.0.0. Patched: 10.0.16, 11.0.1.

The package comes only through `System.Security.Cryptography.Pkcs` 10.0.14, on net8.0 and net9.0. `DbLive.MSSQL` references it directly to replace the vulnerable version of `Microsoft.Data.SqlClient` (0096-12).

Users of `DbLive.MSSQL` 2.0.0 get the same `NU1903` as a warning, but not all of them (verified with SDK 9, 10 and 11): a project with `net8.0;net10.0` gets it, and one for net8.0 or net9.0 with `NuGetAuditMode=all`. A project with one target framework and the default settings does not.

Verified on 2026-12-23 on an unchanged copy of the branch `more-test-frameworks` (8b2a0c1), so it does not come from 0099-07. A no-op restore skips the audit: a machine with an existing restore may not see the error until `dotnet restore --force`.

## Where
`src/Directory.Packages.props`, `DbLive.MSSQL.csproj`, `DbLive.Tests.Common.csproj`: `System.Security.Cryptography.Pkcs` 10.0.14.

## Fix
Decision of the maintainer, 2026-12-23: update `Microsoft.Data.SqlClient` to 6.1.8 and remove the direct reference to `Pkcs`. 6.1.8 (2026-10-28) references the patched `Pkcs` 8.0.2 (net8.0) and 9.0.21 (net9.0), which is the condition that 0096-12 set for the removal. Neither brings `Microsoft.Bcl.Cryptography`.

The other way was `Pkcs` 10.0.16 (10.0.15 is not enough). It restores without errors too, but keeps a reference that is no longer needed, and the next advisory for a 10.0.x package breaks the build again.

`SqlClient` 6.1.5 and later break the check of the transaction after a script, fixed first: 0099-07-02.

## Docs to update
- [x] `docs/llms-full.txt` Section 8: the version of `SqlClient` that the values it cannot read were verified with

## Done when
- [x] `dotnet restore --force` and `dotnet list package --vulnerable --include-transitive` are clean
- [x] The solution builds and all tests pass
- [x] A project that references the packed `DbLive.MSSQL` restores without `NU1903`

## Notes
- `System.Text.Json` 10.0.0 to 10.0.15 is in the same advisory. No project of the solution has a vulnerable version (verified: audit of all packages).
- Not marked as breaking: DbLive does not change, and only a connection string with a wrong certificate setting is affected.

## Result
- `Directory.Packages.props`: `Microsoft.Data.SqlClient` 6.1.4 → 6.1.8, `System.Security.Cryptography.Pkcs` removed, also from `DbLive.MSSQL.csproj` and `DbLive.Tests.Common.csproj`.
- Verified: restore with SDK 10 (all packages audited) and SDK 11 is clean, the solution builds with no warnings, all tests pass, `package-tests.cs` passes with the packed packages. A project for net8.0, net9.0 and net10.0 on the packed `DbLive.MSSQL`, with `NuGetAuditMode=all`, restores without a warning and gets `Pkcs` 8.0.2 and 9.0.21.
