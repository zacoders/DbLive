---
type: bug
priority: medium
created: 2026-12-25
closed: 2026-12-25
---
# PostgreSQL: the detail of an error is redacted, and a failed SQL test has no hint

## Release note
**PostgreSQL: a failed SQL test shows the detail and the hint of the server.** Before, Npgsql redacted the detail (`Detail redacted as it may contain sensitive data. ...`), often the part that says what to fix: the objects that depend on a dropped table, the key of a duplicate row, on PostgreSQL 19 why a function was not found. Now `PostgreSqlFixtureBuilder` and `PostgreSqlContainerFixtureBuilder` add `Include Error Detail=true` to the connection string of the test database, so a failed SQL test and a failed deployment test show it, for example `DETAIL: view v1 depends on table t1`. To leave it out, set `Include Error Detail=false` in the connection string that you give to `PostgreSqlFixtureBuilder`.

Nothing to change on upgrade. To see the detail in the errors of a deployment too, add `Include Error Detail=true` to the connection string of your deployer, and to the one of a fixture builder of your own. The detail of a constraint violation has values of rows, and it is in the log too.

## Problem
Found while moving the tests to PostgreSQL 19 (0099-18).

**1. The reason of an error is in `DETAIL`, which Npgsql redacts.** PostgreSQL 19 moved the reason of "function does not exist" (`42883`) from the hint to the detail. Without `Include Error Detail=true` in the connection string the user sees `Detail redacted as it may contain sensitive data. Specify 'Include Error Detail' in the connection string to include this information.` The fixture builders do not set it, so on 19 the errors say less than on 18. Verified with psql:

| Call | PostgreSQL 13 and 18, `HINT` | PostgreSQL 19, `DETAIL` | PostgreSQL 19, `HINT` |
| --- | --- | --- | --- |
| `abs('x'::text)` | `No function matches the given name and argument types. You might need to add explicit type casts.` | `No function of that name accepts the given argument types.` | `You might need to add explicit type casts.` |
| `call p(1, 2)` of `p(int)` | the same, `No procedure matches ...` | `No procedure of that name accepts the given number of arguments.` | none |
| `call no_such(1)` | the same | `There is no procedure of that name.` | none |

Verified through DbLive on 19: a code file that calls `abs(1, 2)` fails with the redacted detail and an empty `Hint:`. With `Include Error Detail=true` its message has `DETAIL: No function of that name accepts the given number of arguments.`

It is not only 19: on every version the detail of a violated constraint is redacted too (`23505`: `Key (id)=(1) already exists.`, verified on 19 in a SQL test).

**2. The message of a failed SQL test has no hint, on any version.** `TestRunResult.ErrorMessage` for a test that calls `abs(1, 2)` is `42883: function abs(integer, integer) does not exist` and the position (verified on 13 and 18, where the server gives a hint). The hint is only in the log, in the exception data of Npgsql. The error of a deployment has it since 0096-177.

An agent that writes a test or a procedure reads these messages to fix it, and the lost part is the one that says what is wrong.

## Where
- `src/DbLive.PostgreSQL/PostgreSqlDA.cs`: the connection string of every connection, `GetMessage` (the message of a failed SQL test, no hint), `GetSqlError` (the error of a deployment, with the hint)

## Fix
- [x] `PostgreSqlDA` turns `Include Error Detail` on for every connection of DbLive, in deployments and in SQL tests, unless the connection string sets the option itself.
- [x] The types that a deployment created are reloaded for the connection string of the user too: it is no longer the string that DbLive connects with.
- [x] Add the hint of the server to the message of a failed SQL test. The `message` of a test with `expect` does not change: it is compared with the text of the server alone.
- [x] Deployments: leave `Include Error Detail` to the user and recommend it in the docs? No, on by default (maintainer, 2026-12-25): when a deployment fails, any data is important.

## Docs to update
- `docs/llms-full.txt` §11.1 (`SetDbConnection`: the pool, the types), §11.2 (the detail and the hint), §16 (the types)
- `docs/unit-testing/index.md` ("What a failed test shows")
- `docs/deployment/index.md` ("A deployer")

## Done when
- [x] On PostgreSQL 19 a failed SQL test says why the function was not found, with a test
- [x] The message of a failed SQL test has the hint of the server, with a test
- [x] The question about deployments is answered
- [x] Docs updated

## Notes
- 2026-12-27: 0099-24 replaced the way this was done, and with it the decision of 2026-12-25 to turn the detail on by default in deployments. DbLive uses the connection string of the user as it is; the fixture builders add the option to the one of the test database. In a pool of its own DbLive was out of reach of `ClearPool` of the user.
- **What the option adds** (documentation of Npgsql 10.0.1): only `Detail` of errors and notices, and DbLive shows no notices. A successful deployment logs the same.
- **The detail is short** (verified on PostgreSQL 19): one line for a constraint violation, a value cut to 64 characters; one line for each object that depends on a dropped one, up to 100, then `and 53 other objects (see server log for list)`.
- The option is in the connection string, the key of the pool and of the types in Npgsql. Without the second reload a connection of the user that was opened before the deployment failed on an enum that the deployment created (verified: `Connection_string_used_before_the_deployment_reads_the_types_that_it_created` fails without it).
- `NpgsqlConnectionStringBuilder.ContainsKey` is true for every keyword that Npgsql knows, also one that the string does not have; `ShouldSerialize` tells them apart, also for `IncludeErrorDetail` without spaces (verified with Npgsql 10.0.1).
- `ItemTransactionSettingsTests.Isolation_level_does_not_stay_on_the_pooled_connection` needs one pool for DbLive and the user, so its connection string now sets the option.

## Result
- `PostgreSqlDA.WithErrorDetail` gives the connection string of every connection of DbLive; `OnDeployedAsync` reloads the types for that string and for the one of the user; `GetMessage` ends with `HINT: <hint>`.
- Docs: `docs/llms-full.txt` §11.1, §11.2, §16; `docs/deployment/index.md`, `docs/unit-testing/index.md`.
- Tests: `ErrorDetailTests` (new, 4; the two about the detail and the hint fail without the change; pass on PostgreSQL 13, 18 and 19), `PostgreSqlDAMessageTests` (5 new cases). The solution (`Category!=LocalOnly`), 1403 tests in 8 projects, `package-tests.cs` and `mkdocs build --strict` pass.
