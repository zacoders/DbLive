---
type: bug
priority: medium
created: 2026-12-26
closed: 2026-12-27
---
# PostgreSQL: the `expect` line to paste can have the random name of the test database

## Release note
None. `expect` was never released without the fix.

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

On both providers the message also does not say why its line is shorter than the text of the error above it. An agent can "complete" the line with the whole text, and the test fails on the next run.

## Where
- `src/DbLive.PostgreSQL/PostgreSqlDA.cs:519`: `GetTestError`, `TextToExpect` is `MessageText`, or the name of the constraint
- `src/DbLive.MSSQL/MsSqlDA.cs:764`: `GetTextToExpect`, which does it for SQL Server: the longest part of the text around the name of the database
- `src/DbLive/Adapter/SqlTestError.cs`: `TextToExpect`, whose comment promises it for both providers
- `src/DbLive/Deployers/Testing/UnitTestResultChecker.cs:143`: `HowToExpectLines`, the line to paste

## Fix
- [x] The last step of `MsSqlDA.GetTextToExpect` (the longest part around the name of the database) moves to `DbLive`, and both providers call it. The line for the test above is then `'permission denied for database' as message`.
- [x] `GetTestError` on PostgreSQL gets the name of the database from its connection. The name of a constraint stays first, as now.
- [x] On both providers, when the line has only a part of the text, the message says why, before the line, so that the line stays the last one (maintainer, 2026-12-27):

  ```text
  The test raised this error:
  Message: permission denied for database dblive--b9d5fa0e-6a1a-45e2-be97-2218a4185f2b
  Code:    42501
  The line below has only a part of the text: the whole text can name the test database, which has another name on the next run.
  To expect it, write:
  select 'error' as expect, 'permission denied for database' as message;
  ```

## Docs to update
- `docs/llms-full.txt` §8.3: the line that says why
- `docs/unit-testing/index.md` ("Expected errors"): the example of the message
- Both: `message` is not a pattern, and it can be given twice

That the line has only the part that is the same in every database is already in both.

## Done when
- [x] The line to paste has no name of the database on PostgreSQL, with unit tests like `MsSqlDATextToExpectTests`
- [x] A test in `SqlTestExpectedErrorTests` on PostgreSQL pastes the line and passes in another database, as the one on SQL Server does
- [x] The message says why the line is shorter than the text, and does not when it is the whole text, with unit tests
- [x] Docs updated

## Notes
- `expect` is not in 2.0.0, so the release note is `None.`
- 2026-12-27, verified on `postgres:19`: the texts that name the database are `permission denied for database ...` (`create schema`, `create publication`), `permission denied to create temporary tables in database "..."`, `must be owner of database ...`, and an own `raise` with `current_database()`. A missing permission on a table, a schema or an extension does not name it. So it is rare: mostly tests of permissions on the database.
- 2026-12-27, not taken:
  - The whole text in the line and under it "leave out the name of the database" (maintainer's idea): an agent pastes the line as it is, does not know the name for certain, and in most errors there is none. What stays of it is the line that says why, only when the text is cut.
  - `code` in the line when the text names the database: `42501` is any missing permission, too coarse.
  - To cut the name in `UnitTestResultChecker`, for both providers: with a database `Users` the name of a constraint would lose a part, `CK_Users_Name` → `_Name`.
- A database with a short fixed name (a fixture builder of the user) is cut out of the middle of a word too: with `app`, `application id ...` → `lication id ...`. The line still matches, and SQL Server does the same.
- 2026-12-27, maintainer: no `%` in `message` to skip a part of the text. `message` given twice does it already, every one must be in the text, and the docs now say so. Reasons: `%` is in real texts (`must not exceed 100%` would match `must not exceed 1000`); with `%` one expects all of `LIKE`, and `_` and `[ ]` are in names of constraints and in texts of SQL Server; a wide pattern passes on another error.

## Result
- `SqlTestError.WithoutDatabaseName` (from `MsSqlDA.GetTextToExpect`) takes the name of the database out of the text, for both providers. PostgreSQL takes the name from its connection.
- When the line to paste has only a part of the text, `UnitTestResultChecker` says why before it, on both providers. Line ends and spaces around the text do not count. A line with `code` and no text has no such explanation.
- Tests: `SqlTestErrorTests` (new), two in `UnitTestResultCheckerExpectTests` (3 cases). `SqlTestExpectedErrorTests` on PostgreSQL now pastes the lines in another database, with three new texts that name it: `create schema` and `create temporary table` without the permission, an own `raise`. Before the fix it failed: all three lines had the name.
- `message` given twice, which worked before, is in the docs and has tests: one in `UnitTestResultCheckerExpectTests`, a case in `SqlTestExpectedErrorTests` on both providers.
