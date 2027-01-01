---
type: feature
priority: medium
created: 2026-10-31
closed: 2026-12-24
breaking: true
---
# Testing that a procedure raises an error

## Release note
**A SQL test can expect an error.** A test that a procedure rejects bad input, or that a constraint holds, states the error before the act and needs no assert.

```sql
select 'error' as expect, 'Id must be positive.' as message;

exec dbo.AddOrder @CustomerId = 1, @Id = -1;
```

`message` is a part of the text of the error; for a violated constraint or unique index give its name. `code` is the error number, on PostgreSQL the SQLSTATE. Give one of them or both: `select 'error' as expect` alone fails the test, and the message has the line to paste. On SQL Server such a test also passes when the procedure rolls back the whole transaction, runs with `XACT_ABORT ON` or fails on a conversion, where a test that catches the error fails.

To upgrade: a result set of a test whose first column is named `expect` now has this meaning. When your act returns such a column, give it another alias. Tests that catch the error themselves work as before.

SQL Server: a test that catches an error after which only a rollback of the whole transaction is allowed still fails, but its message now says why and what to write. Before, it was only `Uncommittable transaction is detected at the end of the batch. ...`. A procedure that catches such an error and goes on in the transaction, for example writes it to a log table, fails its test with the same message, also with `expect`: let the error reach the caller, and write the log in the application.

## Problem
Validation errors are part of a procedure's contract, so a test that a procedure rejects bad input is common, and among the first tests of a project. tSQLt has `ExpectException`. In DbLive an error in the act fails the test, so the test has to catch the error itself.

SQL Server: the `try`/`catch` pattern (Notes, 2026-11-15) depends on how the procedure fails. Verified through `RunTestAsync` on SQL Server 2025:

| Procedure | Test |
|---|---|
| `throw` without a handler, a constraint violation | passes |
| the usual handler, `begin catch if @@trancount > 0 rollback; throw; end catch` | fails: `The transaction of the test ended before the test did: ...`; the procedure has to be rewritten with a savepoint |
| `set xact_abort on` | fails: `Uncommittable transaction is detected at the end of the batch. The transaction is rolled back.`; no pattern helps |
| a failed conversion | fails the same way |

PostgreSQL: a nested block in `do $$ ... $$` works for a `call` and for a function, and the arranged data stays (verified on PostgreSQL 18). It takes about 12 lines.

Both: a pattern that does not check which error it caught passes when it should not (verified):
- `catch` or `when others then null` that also swallows the test's own "Expected an error.": the test passes when the procedure accepts the bad input.
- SQL Server, a `catch` that lets any other error pass: the test passes on a typo in the name of the procedure.

## Decision
2026-12-24, maintainer: an `expect` result set before the act, with the expected error required: `message`, `code` or both. One task: the feature, its tests, the demo and the docs are all here.

2026-12-24, maintainer: `message` is a part of the text of the error, not the exact text. On SQL Server the text of a `CHECK` violation (547) names the database, and a test database has a random name, so an exact text never matches it (Notes). A part of the text also gives the name of the constraint, so no column of its own is needed for it.

```sql
-- Arrange
insert into dbo.Customers (CustomerId) values (1);

-- Expect
select 'error' as expect, 'Id must be positive.' as message;

-- Act
exec dbo.AddOrder @CustomerId = 1, @Id = -1;
```

PostgreSQL:
```sql
select 'error' as expect, 'id must be positive' as message;
call add_order(1, -1);
```

Why before the act: nothing after the error runs, on PostgreSQL always, on SQL Server after a `throw`. An assert after the act would need a separator that splits the file in two.

Why `expect` and not `'error' as assert` (the proposal of 2026-11-24): result sets before `assert` are the actual ones and those after it the expected ones. After `'error' as assert` would come the act, so one word would have two opposite meanings. `expect` declares before the act, `assert` checks after it, and the rule of `assert` does not change.

Why the error is required: a wrong name of the procedure raises an error after the `expect` result set too (2812 on SQL Server, 42883 on PostgreSQL, verified), and so do a wrong parameter on SQL Server (201) and a syntax error of the act on PostgreSQL (42601). A bare "any error" would pass on all of them.

## Design
- An error before the `expect` result set fails the test, as today: an error in the arrange does not pass it.
- An error after it passes the test when it matches every given column. `message`: the text of the error contains it, case-sensitive, character by character. `code`: the error number on SQL Server, the SQLSTATE on PostgreSQL. For a constraint violation give the name of the constraint as `message`: `select 'error' as expect, 'CK_Users_Name' as message;`. `code` alone is too coarse for it: a `CHECK` and a `FOREIGN KEY` violation are both 547 on SQL Server.
- Neither `message` nor `code`, or only `NULL` or an empty text in them: the test fails. Every text contains an empty one, so an empty `message` would pass on any error.
- The message of that failure has the line to paste, with the error that the act raised (maintainer, 2026-12-24), so the test needs no second run to learn it: `select 'error' as expect, 'Id must be positive.' as message;`, with quotes in the text doubled.
  - A constraint violation: the line has the name of the constraint, not the whole text. The text of a `CHECK` violation on SQL Server names the database, which is another one on the next run, so the whole text would never match (Notes). PostgreSQL gives the name in `PostgresException.ConstraintName`, SQL Server only in the text.
  - The call did not reach the body of the procedure (a wrong name, a wrong or missing parameter, a wrong type of a value): no line to paste, or the test would pass on a typo. The message gives the error and says to check the name and the parameters. How to tell: idea 2 in "Additional ideas".
  - The act raised no error: the message says so and shows a general example.
- Another error: the test fails, and the message shows the expected and the actual error.
- No error: the test fails, `Expected an error, but the test ran without one.`
- Result sets that the act returns before its error are ignored.
- Only an error of the server counts (`SqlException`, `PostgresException`). A timeout or a broken connection fails the test.
- `expect` and `assert` in one test: the test fails with a message that says so. Seen only when both result sets arrive: an `assert` after an act that raised its error never runs, so the docs say it too.
- A misspelled `expect` column, or none (`select 'error'`): the test then has neither `expect` nor `assert`, so it fails when its act raises no error (0099-12). The hint in its message covers `expect` too. `'error' as assert` names `expect` in its message.
- `expect` in `setup.test.sql` does nothing: its result sets are ignored.
- SQL Server, a test that catches an error which dooms the transaction (any run-time error with `XACT_ABORT ON`, a failed conversion) fails with a message of DbLive instead of `Uncommittable transaction is detected ...` (maintainer, 2026-12-24). It names the cause and what to write, and keeps the errors of the server after it: `The test, its setup.test.sql or the code they call caught an error after which SQL Server allows only a rollback of the whole transaction: any run-time error with XACT_ABORT ON, or a failed conversion. Do not catch it in the test, state it before the act: select 'error' as expect, 'a part of its text' as message;`
  - How to tell: 3998 is among `SqlException.Errors`. It is there whenever the error was caught, alone or after 3930 (a write after the `catch`), and it is not there when nobody caught the error (Notes).
  - Only for tests. A migration or a code file with this error keeps the text of the server.

Limits:
- The act is the last statement. What runs after the error is not checked.
- SQL Server: when the act raises several errors, only the first one is compared (`raiserror` and then `throw`: the reader gives the first, verified).
- "Raised the error and wrote nothing" cannot be checked with `expect`. Such a test keeps a `try`/`catch` pattern, with the limits of the table above.

Open questions:
- [x] A test whose act returns a first column named `expect` fails after the upgrade, until the column gets another alias. Is it `breaking: true`, or too rare? `breaking: true` (maintainer, 2026-12-24): #99 goes into 3.0.0 ("Release" in `0099-unit-testing-improvements.md`). The release note says to give the column another alias.
- [x] The error of a doomed transaction (`Uncommittable transaction is detected ...`) does not say what to do. Give it a message of DbLive, as `TransactionEndedMessage` is, or only a row in the docs (§17)? A message of DbLive (maintainer, 2026-12-24), and the row in §17.

## Where
- `src/DbLive.MSSQL/MsSqlDA.cs`, `src/DbLive.PostgreSQL/PostgreSqlDA.cs`: `QueryMultipleAsync` loses the result sets it read before an error. They have to reach the runner together with the error.
- `src/DbLive/Deployers/Testing/UnitTestItemRunner.cs`: after the expected error it must not check `IsTransactionUsableAsync`: the transaction may be gone (SQL Server) or is aborted (PostgreSQL), and the scope rolls it back.
- `src/DbLive/Deployers/Testing/UnitTestResultChecker.cs`: the `expect` result set, the hint in the message of a test without an assert.
- `src/DbLive.MSSQL/MsSqlDA.cs` tells the runner about 3998 (`SqlException` is known only there), `UnitTestItemRunner.cs` has the message, next to `TransactionEndedMessage`.

The text to compare: on PostgreSQL `PostgresException.MessageText`, because `Message` starts with the SQLSTATE (`P0001: id must be positive`); on SQL Server the first of `SqlException.Errors`, because `Message` joins all of them.

## Plan
- [x] Verify the patterns on both engines (Problem)
- [x] Verify when SqlClient and Npgsql raise the error (Notes, 2026-12-24)
- [x] Compare `message` and `code` with the parameters of tSQLt `ExpectException`, from its current docs. A pattern (`like`) is not needed: `message` is a part of the text.
- [x] Data access: the result sets read before the error
- [x] Runner and checker: the rules of Design
- [x] SQL Server: the message of a doomed transaction, with integration tests of the five cases in Notes (2026-12-24)
- [x] Unit tests; integration tests on both engines: every procedure of the table above, an error in the arrange, no error, another error, a typo in the name of the procedure, result sets before the error, a constraint violation by the name of the constraint (`CHECK`, foreign key, primary key, unique constraint, unique index), an empty `message`; the line to paste: the pasted line makes the test pass, also for every constraint violation above and a text with a quote, and a wrong name or parameter gets no line
- [x] Demo tests on both engines (`src/Demo/DemoMSSQL`, `src/Demo/Demo.PostgreSQL.Chinook`). One of "raised the error and wrote nothing" was written and dropped (Notes)
- [x] `src/Demo/DemoMSSQL/Scripts/Tests/Common/unique-user-name.test.sql`: rewrite it with `expect`. It checked nothing when the insert succeeded; 0099-12 corrected its `try`/`catch` pattern.
- [x] The template tests `user-name-is-required.sql` (SQL Server and PostgreSQL): `expect` with the name of the constraint as `message` instead of the `try`/`catch`, the `do` block and `no-error`
- [x] A test with `expect` needs no `assert`: the check of `0099-12-mandatory-assert.md` accepts it, and the message of a test without an assert names `expect` too

## Docs to update
- `docs/llms-full.txt` §0 rule 19 and §8.2 (a procedure that rolls back needs no savepoint for a test with `expect`), §8.3, §8.4, §17 (the new messages), §18.1 (template)
- `docs/unit-testing/index.md` ("Anatomy of a test", "Assertions", "Custom checks", "Code that rolls back the transaction")
- `docs/gettingstarted.md` (the template test in the table of files)
- `README.md` ("Supported assertions")
- `docs/llms.txt`, `docs/versioning.md` ("SQL test semantics"), `docs/examples/index.md` (found while working)
- Comparison page (0099-05): `ExpectException` row

## Done when
- [x] Decision on a built-in check of an error recorded
- [x] `expect` works on SQL Server and PostgreSQL, with unit and integration tests
- [x] Demo and template tests use it
- [x] A test that catches an error which dooms the transaction fails with the message of DbLive (SQL Server)
- [x] Docs updated (without a pattern for "raised the error and wrote nothing", see Notes)

## Additional ideas
Only additional ideas for this task (2026-12-24), not part of Design, Plan or Done when, except 2. The names of the columns are proposals. "Verified" here means with the drivers alone, on SQL Server 2025 and PostgreSQL 18; none of it is written in DbLive.

2026-12-24, maintainer, after a review by an agent as a user of the tests (chat):
- 1 is not needed: `message` is a part of the text and takes the name of the constraint (Decision).
- 2 is done with this task: Design has it, the facts it needs are below.
- 3 to 6 are not done. 3 and 4 put SQL into string literals and add a small language of our own for rare cases. 5: a C# test does it with the connection string of the test database (`0099-10-connection-string-of-test-database.md`). 6 is a report that nobody asked for.

1. **The name of the violated constraint**, a third way to give the expected error, next to `message` and `code`:
   ```sql
   select 'error' as expect, 'CK_Users_Name' as violates;
   ```
   - Why: `code` is too coarse for a constraint. On SQL Server a `CHECK` and a `FOREIGN KEY` violation are both 547 (verified), so a test of `CK_Users_Name` with `code` passes on an error of a foreign key too. The template tests are to use `code` (Plan).
   - PostgreSQL gives the name in `PostgresException.ConstraintName` (verified for a `CHECK`). SQL Server has it only in the text of the error (verified for 547; not checked for a unique index and a primary key).
   - `constraint` is a reserved word in T-SQL, so `violates`.
2. **The failed test suggests the expected error.** An `expect` without `message` and `code` fails, as in Design, but the example in its message is the line to paste, with the error that the act raised. When the call did not reach the body of the procedure, the message says to check its name and parameters instead.
   - SQL Server (verified): `SqlError.Procedure` is empty for a wrong name (2812); `LineNumber` is 0 for a wrong or missing parameter (201) and a wrong type of a value (8114); an error raised in the body has both. An error of a statement of the test itself has an empty `Procedure` too.
   - PostgreSQL (verified): `Where` is empty for a wrong name (42883), and also for an `insert` in the test itself, so the SQLSTATE is needed too.
3. **"Raised the error and wrote nothing"**, today a limit in Design:
   ```sql
   select 'error' as expect, 'Id must be positive.' as message,
          'select * from dbo.Orders where Id = -1' as no_rows;
   ```
   - After the expected error DbLive runs the query in the same transaction; the test passes when it returns no rows.
   - Only a SQL Server procedure that does not roll back can leave a part of its writes (verified: the row written before the `throw` is there). After the usual handler, `XACT_ABORT ON` and a failed conversion the whole transaction is gone, with the arranged data (verified). PostgreSQL rolls back what the failed statement wrote (verified).
4. **A table of cases: the act as data.** All the errors of a procedure in one file:
   ```sql
   insert into dbo.Customers (CustomerId) values (1);

   select expect, act, message from (values
       ('error',   'exec dbo.AddOrder @CustomerId = 1,  @Id = -1', 'Id must be positive.'),
       ('error',   'exec dbo.AddOrder @CustomerId = 99, @Id = 1',  'Customer not found.'),
       ('success', 'exec dbo.AddOrder @CustomerId = 1,  @Id = 1',  null)
   ) t (expect, act, message);
   ```
   - DbLive runs every `act` as a command of its own. It gets the error of every procedure of the table in Problem that way (verified). The `success` row shows that the procedure does not reject everything.
   - Cost: SQL in string literals, and the arrange runs again for every case, because the rollback of a procedure removes it.
5. **A test without the surrounding transaction, on a copy of the database.** No new syntax for the check: a plain `try`/`catch` with `if @@trancount > 0 rollback` in the `catch`. The code runs as it does in production, and what it wrote before the error can be checked.
   - SQL Server (verified): the `catch` gets the error of every procedure of the table in Problem, and the arranged data stays. Without that `rollback` the test of the `XACT_ABORT ON` procedure still fails.
   - Time on a tiny database (verified): the return to a database snapshot on SQL Server about 0.4 s, `create database ... template` on PostgreSQL about 0.1 s.
   - Cost: such tests run one at a time, and do not suit `RunAllTestsAsync` on a database that is already deployed.
6. **Coverage of errors** (not verified). DbLive collects the errors that the code raises (`throw`, `raise exception`) and the constraints of the database, and reports those that no test expected: `dbo.AddOrder: no test expects the error 50002`.

## Notes
- 2026-11-03: moved from #96 (0096-24) to #99.
- 2026-11-15, from 0096-76: a test whose transaction ended before the test did fails ("The transaction of the test ended before the test did ..."). On SQL Server the usual handler of a procedure, `begin catch if @@trancount > 0 rollback; throw; end catch`, ends the transaction of the test when the test catches the error, so the patterns here must not roll back the test transaction: the procedure rolls back to a savepoint of its own inside a transaction of its caller (`docs/llms-full.txt` §8.2, "Code that rolls back the transaction" in `docs/unit-testing/index.md`). Verified on SQL Server 2025 with this test of such a procedure, a `rows` assertion on the error message and on the arrange data (`SqlTestTransactionTests` in `DbLive.MSSQL.Tests`):
  ```sql
  begin try
      exec dbo.AddOrder @Id = -1;
      throw 50001, 'Expected an error.', 1;
  end try
  begin catch
      if error_number() = 50001 throw;
      select error_message() as Error;
  end catch
  ```
- 2026-11-24: an `error` assert proposed, placed before the act (`select 'error' as assert, '...' as message`). Replaced by `expect` on 2026-12-24 (Decision).
- 2026-11-24, decision of the maintainer: the assert becomes mandatory after 2.0.0 (`0099-12-mandatory-assert.md`). Then a pattern that checks with `throw` ends with the new assert value, or checks the error message with `rows` as the pattern above does.
- 2026-11-26: a review of the docs by an agent that played a new user (chat with the maintainer) is for building the check into DbLive: documented patterns alone leave every test with their pitfalls. It put this task first among the tasks of #99 (Notes of `0099-unit-testing-improvements.md`). Input for the maintainer, not a decision.
- 2026-12-24, verified with the drivers alone, the way the data access reads (SQL Server 2025 with SqlClient, PostgreSQL 18 with Npgsql, in a `TransactionScope`, `IMPLICIT_TRANSACTIONS ON` on SQL Server):
  - The result set before the act is read first, then `NextResult` raises the error of the act. The same for the usual handler, `XACT_ABORT ON`, a failed conversion, a constraint violation, and an act that returns rows before its error.
  - An error in the arrange comes before that result set is read, also on SQL Server for an error after which the batch goes on (547): from `ExecuteReader`, or from `NextResult` when the arrange returned a result set. When the act fails too, `ExecuteReader` gives both errors in one exception, and the result set is still not read.
  - A syntax error in the act fails the whole batch on SQL Server, before any result set. On PostgreSQL it comes after the result set, as an error of the act does.
  - Nothing stays in the database in any of these cases.
- 2026-12-24, verified, the texts of constraint violations on SQL Server 2025 in a database `DbLive--1f0c` and on PostgreSQL 18. Each has the name of the constraint or the index:
  - 547: `The INSERT statement conflicted with the CHECK constraint "CK_Users_Name". The conflict occurred in database "DbLive--1f0c", table "dbo.Users", column 'Name'.`
  - 2627: `Violation of UNIQUE KEY constraint 'UQ_Users_Email'. Cannot insert duplicate key in object 'dbo.Users'. The duplicate key value is (e).`
  - 2601: `Cannot insert duplicate key row in object 'dbo.Users' with unique index 'IX_Users_Name'. The duplicate key value is (a).`
  - PostgreSQL: `new row for relation "users" violates check constraint "ck_users_name"`
- 2026-12-24, verified through `RunTestAsync` on SQL Server 2025, the errors of the server in `SqlException.Errors`:

  | Test | Errors |
  |---|---|
  | catches the `throw` of a procedure with `XACT_ABORT ON`, then selects the message | 3998 |
  | the same, then writes to a table in the `catch` | 3930, 3998 |
  | catches a failed conversion, then selects | 3998 |
  | does not catch the `throw` of a procedure with `XACT_ABORT ON` | 50001 of the `throw` |
  | the same, the procedure has a `catch` with `throw` | 50001 of the `throw` |

- 2026-12-24: a helper procedure like `tSQLt.ExpectException` was not considered further: helpers were rejected in 0099-01.
- 2026-12-24, the parameters of tSQLt `ExpectException` (tsqlt.org, read on this day): `@ExpectedMessage`, `@ExpectedMessagePattern`, `@ExpectedErrorNumber`, `@ExpectedSeverity`, `@ExpectedState`, and `@Message`, a text for the failure. All are optional, and without any of them every error passes the test. `message` and `code` cover the message, the pattern and the number. Severity and state are left out: they rarely tell two errors apart, and PostgreSQL has no state.
- 2026-12-24, verified, how the server names the place of an error (`IsErrorOfCall` in both data accesses):
  - SQL Server: a wrong parameter (201, 8144, 8146, 8114, 206, 8162) names the procedure and has line 0. A wrong name (2812, 208, 4121) names no procedure. A value of a wrong type for a function (241, 242, 245, 8114, 8115) names none either, as an error in dynamic SQL and in an inlined scalar function does.
  - PostgreSQL: `Where` is empty for an error of a statement of the test, and `PL/pgSQL function inline_code_block ...` in a `do` block. Then the SQLSTATE tells: class 42 without 42501, 3F000, 22P02, 22003, 22007, 22008.
  - An error of the test's own `insert` with such a number gets no line to paste. The message says how to state it, so the mistake costs a second look and no wrong test.
- 2026-12-24, verified, SQL Server texts with the name of the database: 547, 515 (`NOT NULL`), 2628 (truncation), 229 (permission). The line to paste has the name of the constraint for 547, 2627 and 2601, the text up to the column for 515, otherwise the longest part next to the name of the database.
- 2026-12-24, verified: SQL Server ends the generated name of a constraint differently in every database (`CK__Users__Name__4BAC3F29`, `PK__Users__3214EC07...`), so the line to paste has it without the end (`CK__Users__Name__`).
- 2026-12-24, verified: `print` and `raiserror` of severity 10 before the error do not take the place of the first error.
- 2026-12-24, verified: a handler that raises its own error with `raiserror` under `XACT_ABORT ON` gives the driver only that error, without 3998. So it can be expected.
- 2026-12-24, verified on both: a `COMMIT` of the test's transaction before the expected error is not detected. The test passes, and the committed row stays. The data access cannot tell it from an error that ended the transaction itself. Written in the docs as a limit, not guarded: `0099-03-01-commit-before-expected-error.md`.
- 2026-12-24, verified: PostgreSQL checks a deferred constraint at the commit, which a test never reaches; with `set constraints all immediate;` after the act it can be expected.
- 2026-12-24, maintainer: a test that catches the error to check that the procedure wrote nothing is an antipattern. It needs a savepoint in the procedure only for the test. So the demo and the docs do not have it. The maintainer rewrote `sales.AddOrder` with `XACT_ABORT ON` and the limit checked before the insert; its test is a plain `expect` (`AddOrder_rejects_order_over_limit.test.sql`).
- 2026-12-24, decided while working, not by the maintainer:
  - an unknown column next to `expect`, several rows and a second `expect` result set fail the test: a misspelled `mesage` would otherwise not be compared;
  - white space in `message` and `code` counts as empty;
  - a misspelled `expect` gets its hint also when the act raised its error, next to that error;
  - an error that ends the session (SQL Server severity 20 and higher, PostgreSQL `FATAL`) cannot be expected;
  - when the code caught an error that dooms the transaction, a test with `expect` fails with the message about it: the only error that arrives is the one of the transaction (3998, 3930).

## Result
- `expect` works on SQL Server and PostgreSQL as in Design. `ExpectedError` reads the result set and compares the error, `UnitTestResultChecker.ValidateTestError` gives the messages.
- Data access: `ExecuteQueryMultipleAsync` puts the error of the server, its place and the result sets before it into `DbLiveSqlException.TestError`. `UnitTestItemRunner` checks it against `expect`, and does not look at the transaction after an expected error.
- SQL Server: `DbLiveSqlException.CaughtUncommittableError` (3998) gives the message of a test, its setup file or their code that caught an error which dooms the transaction. Deployments keep the text of the server.
- `'error' as assert` names `expect` in its message, and so does the message of a test without an assert.
- No change of the public API and of the `dblive` tables.
- Demo: `sales.AddOrder` with two tests (DemoMSSQL), `change_quantity` with two tests and `invoice_line_needs_a_track.sql` (Chinook). `unique-user-name.test.sql` and both template tests use `expect`.
- Tests: `UnitTestResultCheckerExpectTests`, `UnitTestItemRunnerTests`, `MsSqlDATextToExpectTests`, and `SqlTestExpectedErrorTests` on both providers. The line to paste is checked by running the tests again with it, on SQL Server in another database.
- All test projects, the package tests with both templates and `mkdocs build --strict` pass.
