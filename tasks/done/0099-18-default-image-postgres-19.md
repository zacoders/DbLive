---
type: chore
priority: medium
created: 2026-12-25
closed: 2026-12-25
breaking: true
---
# The default PostgreSQL image is `postgres:19`

## Release note
**The default image of `PostgreSqlContainerFixtureBuilder` is `postgres:19`; it was `postgres:18`.** Your SQL tests and the deployment test run on PostgreSQL 19 after the upgrade, unless you pass an image. A test that depends on the version of the server can fail there, for example one that compares the hint of an error.

Test on the major version of your production server. To stay on PostgreSQL 18, pass the image: `new PostgreSqlContainerFixtureBuilder(project, "postgres:18")`. The minimum version of the server does not change: PostgreSQL 13.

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
- [x] Run `DbLive.PostgreSQL.Tests` and `Demo.PostgreSQL.Chinook.Tests` on `postgres:19` first. When something fails, write it to the Notes: a fault of DbLive gets a task of its own, and the maintainer decides whether the image changes in 3.0.0.
- [x] Check `PostgreSqlSchemaSnapshot` against the catalog of PostgreSQL 19: a new kind of object or a new column that the schema check of the deployment test should compare.
- [x] Change the image in the four places above.

What a user does, for the release note: nothing, or pass the image to stay on PostgreSQL 18: `new PostgreSqlContainerFixtureBuilder(project, "postgres:18")`. Recommend the major version of the production server.

## Docs to update
- `docs/llms-full.txt` §2 (the servers of the tests), §11.2 (the hint of `42883`), §11.5 (the default image), §13.1 (the example). "Verified on PostgreSQL 18" next to a described behavior stays: it says where it was verified.
- `docs/versioning.md`: the default image, and the example of a new major version (`postgres:19` to `postgres:20`)
- `docs/unit-testing/index.md` (the default images), `src/DbLive.Testcontainers.PostgreSQL/README.md`
- `Development.md` ("Minimum server versions": the tests run on PostgreSQL 18)

## Done when
- [x] The PostgreSQL tests, the Chinook demo and `package-tests.cs` pass on `postgres:19`
- [x] Docs updated

## Notes
- **The first run on `postgres:19` (19.0), before any other change** (verified): `DbLive.PostgreSQL.Tests` 147 of 148, `Demo.PostgreSQL.Chinook.Tests` 11 of 11, `package-tests.cs` with the template, and `SqlServerAndPostgreSqlInOneProcessTests` pass.
- **The one failure is the text of a hint, not a fault of the deployment.** `CodeFileFailureTests.Failed_code_file_has_the_hint_of_the_server_in_its_message` compared the whole hint of `42883`. PostgreSQL 19 moved the reason, its first sentence, into `DETAIL`. The test now checks the part that both have; its class passes on 13, 18 and 19.
- Npgsql redacts `DETAIL`, so on 19 this error says less than on 18: 0099-21.
- **The schema snapshot needs no change** (verified by comparing the columns of `pg_catalog` in 18.7 and 19.0): no new catalog table, and 13 new columns, of foreign data wrappers, publications, subscriptions, and the constructor functions of a range type. The snapshot does not compare the first three, and the server creates the constructors with the range.
- 2026-12-25, maintainer (chat): change the image, after these results.

## Result
- `PostgreSqlContainerFixtureBuilder.DefaultImage` is `postgres:19`; the template and the Chinook demo take it. `PostgreSqlFixture`, `SqlServerAndPostgreSqlInOneProcessTests` and `package-tests.cs` name the same image.
- Docs: `docs/llms-full.txt` §2, §11.2, §11.5, §13.1; `docs/versioning.md`, `docs/unit-testing/index.md`, `Development.md`, `src/DbLive.Testcontainers.PostgreSQL/README.md`.
- Tests (`Category!=LocalOnly`), all pass: the solution, 1394 tests in 8 projects; `package-tests.cs` on the packed packages, with the solutions of the template; `mkdocs build --strict`.
