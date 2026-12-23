---
type: chore
priority: high
created: 2026-12-23
---
# Restore fails on a vulnerable Microsoft.Bcl.Cryptography

## Problem
Restore fails with `NU1903` (warnings are errors in `Directory.Build.props`), so a clean CI build fails too:

`Package 'Microsoft.Bcl.Cryptography' 10.0.14 has a known high severity vulnerability, https://github.com/advisories/GHSA-jhxf-6qff-p2jg`

The advisory (CVE-2026-128145, denial of service) was published on 2026-12-10. Vulnerable: 10.0.0 to 10.0.15 and 11.0.0. Patched: 10.0.16, 11.0.1.

The package comes through `System.Security.Cryptography.Pkcs` 10.0.14, which `DbLive.MSSQL` references directly to replace the vulnerable version of `Microsoft.Data.SqlClient` (0096-12). Users of `DbLive.MSSQL` get the same `NU1903`, as a warning.

Verified on 2026-12-23 on an unchanged copy of the branch `more-test-frameworks` (8b2a0c1), so it does not come from 0099-07. A no-op restore skips the audit: a machine with an existing restore may not see the error until `dotnet restore --force`.

## Where
`src/Directory.Packages.props`: `System.Security.Cryptography.Pkcs` 10.0.14.

## Fix
`System.Security.Cryptography.Pkcs` 10.0.16. Verified on the same copy: the solution restores without errors. 10.0.15 is not enough.

## Done when
- [ ] `dotnet restore --force` and `dotnet list package --vulnerable --include-transitive` are clean
- [ ] The solution builds and all tests pass
