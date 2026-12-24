---
type: feature
priority: medium
created: 2026-10-31
---
# Testing that a procedure raises an error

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
- An error after it passes the test when it matches every given column. `message`: the exact text. `code`: the error number on SQL Server, the SQLSTATE on PostgreSQL. `code` suits a constraint violation, whose message is long and names objects.
- Neither `message` nor `code`, or only `NULL` in them: the test fails with a message that shows an example.
- Another error: the test fails, and the message shows the expected and the actual error.
- No error: the test fails, `Expected an error, but the test ran without one.`
- Result sets that the act returns before its error are ignored.
- Only an error of the server counts (`SqlException`, `PostgresException`). A timeout or a broken connection fails the test.
- `expect` and `assert` in one test: the test fails with a message that says so. Seen only when both result sets arrive: an `assert` after an act that raised its error never runs, so the docs say it too.
- A misspelled `expect` column, or none (`select 'error'`): the typo guard of `assert` covers it too, or a test whose act raises no error passes without a check. `'error' as assert` names `expect` in its message.
- `expect` in `setup.test.sql` does nothing: its result sets are ignored.

Limits:
- The act is the last statement. What runs after the error is not checked.
- SQL Server: when the act raises several errors, only the first one is compared (`raiserror` and then `throw`: the reader gives the first, verified).
- "Raised the error and wrote nothing" cannot be checked with `expect`. Such a test keeps a `try`/`catch` pattern, with the limits of the table above.

Open questions:
- [ ] A test whose act returns a first column named `expect` fails after the upgrade, until the column gets another alias. Is it `breaking: true`, or too rare?
- [ ] The error of a doomed transaction (`Uncommittable transaction is detected ...`) does not say what to do. Give it a message of DbLive, as `TransactionEndedMessage` is, or only a row in the docs (§17)?

## Where
- `src/DbLive.MSSQL/MsSqlDA.cs`, `src/DbLive.PostgreSQL/PostgreSqlDA.cs`: `QueryMultipleAsync` loses the result sets it read before an error. They have to reach the runner together with the error.
- `src/DbLive/Deployers/Testing/UnitTestItemRunner.cs`: after the expected error it must not check `IsTransactionUsableAsync`: the transaction may be gone (SQL Server) or is aborted (PostgreSQL), and the scope rolls it back.
- `src/DbLive/Deployers/Testing/UnitTestResultChecker.cs`: the `expect` result set, the typo guard.

The text to compare: on PostgreSQL `PostgresException.MessageText`, because `Message` starts with the SQLSTATE (`P0001: id must be positive`); on SQL Server the first of `SqlException.Errors`, because `Message` joins all of them.

## Plan
- [x] Verify the patterns on both engines (Problem)
- [x] Verify when SqlClient and Npgsql raise the error (Notes, 2026-12-24)
- [ ] Compare `message` and `code` with the parameters of tSQLt `ExpectException`, from its current docs. A pattern for the message (`like`) can come later.
- [ ] Data access: the result sets read before the error
- [ ] Runner and checker: the rules of Design
- [ ] Unit tests; integration tests on both engines: every procedure of the table above, an error in the arrange, no error, another error, a typo in the name of the procedure, result sets before the error
- [ ] Demo tests on both engines (`src/Demo/DemoMSSQL`, `src/Demo/Demo.PostgreSQL.Chinook`), one of them of "raised the error and wrote nothing"
- [ ] `src/Demo/DemoMSSQL/Scripts/Tests/Common/unique-user-name.test.sql` checks nothing when the insert succeeds: `@ErrorMessage` stays `NULL`, and `if NULL not like ...` does not run the `throw` (from the code, not run). Rewrite it with `expect`.
- [ ] The template tests `user-name-is-required.sql` (SQL Server and PostgreSQL): `expect` with `code` instead of the `try`/`catch` and the `do` block
- [ ] `0099-unit-testing-improvements.md`, "Mandatory assert": a test with `expect` needs no `assert`; its line about 0099-03 still names the `error` assert

## Docs to update
- `docs/llms-full.txt` §0 rule 19 and §8.2 (a procedure that rolls back needs no savepoint for a test with `expect`), §8.3, §8.4, §17 (the new messages), §18.1 (template)
- `docs/unit-testing/index.md` ("Anatomy of a test", "Assertions", "Custom checks", "Code that rolls back the transaction")
- `docs/gettingstarted.md` (the template test in the table of files)
- `README.md` ("Supported assertions")
- Comparison page (0099-05): `ExpectException` row

## Done when
- [x] Decision on a built-in check of an error recorded
- [ ] `expect` works on SQL Server and PostgreSQL, with unit and integration tests
- [ ] Demo and template tests use it
- [ ] Docs updated, with the pattern for "raised the error and wrote nothing"

## Additional ideas
Only additional ideas for this task (2026-12-24): not decided, not part of Design, Plan or Done when. The names of the columns are proposals. "Verified" here means with the drivers alone, on SQL Server 2025 and PostgreSQL 18; none of it is written in DbLive.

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
- 2026-11-24, decision of the maintainer: the assert becomes mandatory after 2.0.0 ("Mandatory assert" in `0099-unit-testing-improvements.md`). Then a pattern that checks with `throw` ends with the new assert value, or checks the error message with `rows` as the pattern above does.
- 2026-11-26: a review of the docs by an agent that played a new user (chat with the maintainer) is for building the check into DbLive: documented patterns alone leave every test with their pitfalls. It put this task first among the tasks of #99 (Notes of `0099-unit-testing-improvements.md`). Input for the maintainer, not a decision.
- 2026-12-24, verified with the drivers alone, the way the data access reads (SQL Server 2025 with SqlClient, PostgreSQL 18 with Npgsql, in a `TransactionScope`, `IMPLICIT_TRANSACTIONS ON` on SQL Server):
  - The result set before the act is read first, then `NextResult` raises the error of the act. The same for the usual handler, `XACT_ABORT ON`, a failed conversion, a constraint violation, and an act that returns rows before its error.
  - An error in the arrange comes before that result set is read, also on SQL Server for an error after which the batch goes on (547): from `ExecuteReader`, or from `NextResult` when the arrange returned a result set. When the act fails too, `ExecuteReader` gives both errors in one exception, and the result set is still not read.
  - A syntax error in the act fails the whole batch on SQL Server, before any result set. On PostgreSQL it comes after the result set, as an error of the act does.
  - Nothing stays in the database in any of these cases.
- 2026-12-24: a helper procedure like `tSQLt.ExpectException` was not considered further: helpers were rejected in 0099-01.
