---
type: bug
priority: medium
created: 2026-12-26
---
# PostgreSQL: the `expect` line to paste can have the random name of the test database

## Problem
Found by a code review of the branch before 3.0.0.

A bare `select 'error' as expect;` fails and gives the line to paste (0099-03). The docs promise that the line has only the part of the text that is the same in every database. On SQL Server DbLive takes the name of the database out of the text. On PostgreSQL it does not: the line has the whole text of the error, and a test database has a random name.

Verified on `postgres:19` with this test:

```sql
select 'error' as expect;
set local role app_user;
create schema x;
```

It gives `select 'error' as expect, 'permission denied for database dblive--b9d5fa0e-6a1a-45e2-be97-2218a4185f2b' as message;`. With that line pasted, the next run has another database and fails with `The test raised another error than the expected one`.

An agent follows the message word for word, and gets a test that never passes again.

## Where
- `src/DbLive.PostgreSQL/PostgreSqlDA.cs:558`: `GetTestError`, `TextToExpect` is `MessageText`, or the name of the constraint
- `src/DbLive.MSSQL/MsSqlDA.cs:675`: `GetTextToExpect`, which does it for SQL Server: the longest part of the text around the name of the database
- `src/DbLive/Adapter/SqlTestError.cs`: `TextToExpect`, whose comment promises it for both providers

## Fix
- [ ] The last step of `MsSqlDA.GetTextToExpect` (the longest part around the name of the database) moves to `DbLive`, and both providers call it. The line for the test above is then `'permission denied for database' as message`.
- [ ] `GetTestError` on PostgreSQL gets the name of the database from its connection. The name of a constraint stays first, as now.

## Docs to update
None: `docs/llms-full.txt` §8.3 and `docs/unit-testing/index.md` ("Expected errors") already say what the fix makes true.

## Done when
- [ ] The line to paste has no name of the database on PostgreSQL, with unit tests like `MsSqlDATextToExpectTests`
- [ ] A test in `SqlTestExpectedErrorTests` on PostgreSQL pastes the line and passes in another database, as the one on SQL Server does

## Notes
- `expect` is not in 2.0.0, so the release note is `None.`
