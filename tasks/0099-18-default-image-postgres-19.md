---
type: chore
priority: medium
created: 2026-12-25
breaking: true
---
# The default PostgreSQL image is `postgres:19`

## Goal
`PostgreSqlContainerFixtureBuilder` without an image takes `postgres:19` instead of `postgres:18`, and the tests of DbLive run on PostgreSQL 19.

Decision of the maintainer, 2026-12-25 (chat): in 3.0.0, if the tests pass on it.

## Problem
A new major version of the database in the default image is a breaking change (`docs/versioning.md`): a SQL test or the schema check of the user can fail on it with no change on their side. So after 3.0.0 the next chance is 4.0.0, and until then the users test on an older server than the current one.

Checked on Docker Hub on 2026-12-25: `postgres:19` exists and has the same digest as `postgres:latest`; it is 19.0, there is no 19.1 yet. When the image was pinned (0096-62, 2026-11-08), Docker Hub had no `postgres:19`.

SQL Server stays on `2025-latest`: the registry has no later version.

## Where
- `src/DbLive.Testcontainers.PostgreSQL/PostgreSqlContainerFixtureBuilder.cs:21` (`DefaultImage`) and the doc comment of the constructor
- `src/DbLive.PostgreSQL.Tests/PostgreSqlFixture.cs:10`
- `src/DbLive.MSSQL.Tests/SqlServerAndPostgreSqlInOneProcessTests.cs:33`
- `.github/scripts/package-tests.cs:100`

The template and `Demo.PostgreSQL.Chinook.Tests` take the default.

## Fix
- [ ] Run `DbLive.PostgreSQL.Tests` and `Demo.PostgreSQL.Chinook.Tests` on `postgres:19` first. Not run yet. When something fails, write it to the Notes: a fault of DbLive gets a task of its own, and the maintainer decides whether the image changes in 3.0.0.
- [ ] Check `PostgreSqlSchemaSnapshot` against the catalog of PostgreSQL 19: a new kind of object or a new column that the schema check of the deployment test should compare.
- [ ] Change the image in the four places above.

What a user does, for the release note: nothing, or pass the image to stay on PostgreSQL 18: `new PostgreSqlContainerFixtureBuilder(project, "postgres:18")`. Recommend the major version of the production server.

## Docs to update
- `docs/llms-full.txt` §2 (the servers of the tests), §11.5 (the default image), §13.1 (the example). "Verified on PostgreSQL 18" next to a described behavior stays: it says where it was verified.
- `docs/versioning.md`: the default image, and the example of a new major version (`postgres:19` to `postgres:20`)
- `docs/unit-testing/index.md` (the default images), `src/DbLive.Testcontainers.PostgreSQL/README.md`
- `Development.md` ("Minimum server versions": the tests run on PostgreSQL 18)

## Done when
- [ ] The PostgreSQL tests, the Chinook demo and `package-tests.cs` pass on `postgres:19`
- [ ] Docs updated
