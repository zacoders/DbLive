---
type: bug
priority: low
created: 2026-12-28
closed: 2026-12-28
---
# SQL Server: a test with `execute as` and no `revert` breaks the next test when its transaction was rolled back

## Release note
**SQL Server: a script that runs `EXECUTE AS` without `REVERT` fails with an error that says so.** SQL Server kills the session of such a script when the next one gets it. DbLive 2.0.0 failed with `Cannot continue the execution because the session is in the kill state.`, for a SQL test sometimes in the test after it.
- A migration, a code file, a BeforeDeploy or AfterDeploy script, a SQL test or its `setup.test.sql` now fails with `The script did not go back to its user: ...`. Add `REVERT`, or run the statements with `EXEC ('...') AS USER = '...'`, which goes back by itself.
- A SQL test that ends with an error does not break the next test any more. When it is the error that the test expects (`expect`), the test passes: the error may have skipped the `REVERT`.

## Problem
Found while working on 1009.

A test that runs as another user and does not go back with `revert` breaks the next test, when the transaction of the first one was rolled back before its end. Verified through `RunTestAsync` on SQL Server 2017 and 2025 with the change of 1009; 2.0.0 does the same with a `rollback` in the test (2025):

```sql
execute as user = 'U1';
select 'error' as expect, 'boom' as message;
exec dbo.P;                      -- rolls back in its CATCH block and rethrows 'boom'
```

This test passes. The next one, whatever it does, fails, and the one after it passes again:

```text
Cannot continue the execution because the session is in the kill state.
```

Nothing points to the test that left the user. The usual error handler (`if @@trancount > 0 rollback; throw`) is enough, so a test of an error under a user with few rights can do it. The other cases, verified in the same way:

| `execute as` without `revert` in | Then | Which test fails with this error |
|---|---|---|
| a test | the code under test rolls back | the next one |
| a test | the test or a procedure leaves a transaction open, and DbLive rolls it back | the next one |
| `setup.test.sql` | nothing | its own test: it gets the session of the setup file |
| `setup.test.sql` | `rollback` | the next one |
| a test | nothing, the transaction is kept | none |

It comes from the connection pool: the session goes back to the pool under the other user, and SQL Server kills it when the next test gets it. The same happens with SqlClient alone, without DbLive (verified, SQL Server 2025). When the test keeps its transaction, the rollback of the scope takes the session out of the pool, and the next test passes (`Test_that_does_not_revert_its_execute_as_does_not_break_the_next_test`).

## Where
- `src/DbLive.MSSQL/MsSqlDA.cs`, `GetEndTestGuardSql`: the query after a test
- `src/DbLive.MSSQL/MsSqlDA.cs`, `ExecuteGuardedAsync`: `setup.test.sql` and the scripts of a deployment (the latter not tried)

## Fix
Decisions of the maintainer, 2026-12-28:

- **A script that ends without an error under another user fails**, with a message that says what to do: a test, `setup.test.sql` and every script of a deployment.
- **A script that ends with an error does not fail for the user**, also a test that gets the error it expects: DbLive goes back itself and says nothing. The error may have skipped the `revert` (`throw` ends the batch). DbLive treats a transaction left open after an error the same way.
- **The session is repaired in both cases**, or the next test would fail too.

How:
- **Find it** with `revert with cookie = 0x00`: nothing happens for the user of the connection, and an error comes for another one (15591, 15199, 15196). It is the last statement of the query that DbLive runs after a script anyway, so it costs no trip to the server. The error rolls back the transaction, so it comes after the read of the state, and not after an error of the script.
- **Repair** with `revert` 32 times, the limit of nested `execute as`. When it fails (`use` after `execute as`, `with no revert`), `SqlConnection.ClearPool`.

Questions:
- [x] Repair the session, or fail the test with a message that says to add `revert`? Both: see the decisions.

## Docs to update
- `docs/llms/running-tests.txt` §8.2, `docs/llms/test-failures.txt` §17.2, `docs/unit-testing/index.md` ("Code that runs as another user")
- `docs/llms/deployment.txt` §10, `docs/llms/code.txt` §6, `docs/llms/exceptions.txt` §17, `docs/deployment/migrations.md` ("EXECUTE AS and REVERT"), `docs/deployment/code.md`

## Done when
- [x] The next test passes, or the test without `revert` fails and says why; an integration test for a rollback in the code under test and for a transaction left open
- [x] The same for `setup.test.sql`
- [x] Checked for a deployment script that does not revert
- [x] Docs updated

## Notes
All of 2026-12-28, with SqlClient 6.1.8.

- **Ways to find another user**, verified on SQL Server 2017 and 2025:

  | Way | Misses |
  |---|---|
  | `suser_sname()` and `user_name()` before and after | `execute as user = 'dbo'` and `execute as login = 'sa'` of `sa` |
  | `sys.login_token` before and after | `execute as login = 'sa'` of `sa` |
  | `revert with cookie = 0x00` | nothing |

  SQL Server kills the session in the missed cases too. An `execute as` inside a procedure ends with it, so only the text of the script can leave a user.
- **Azure SQL Database**, verified: the same, with other words. The next session fails with `A severe error occurred on the current command.` in a `TargetInvocationException`. `execute as login` (40517) and `use` (40508) do not run there. One trip to the server took about 230 ms, which is why the check has no command of its own.
- **`ClearPool` for every test** would do, but costs about 69 ms (local server, against 2.6 ms for a small test), so only when `revert` fails. It does not help `setup.test.sql`: its test gets the session of the same transaction.
- **A script through `sp_executesql`** does not help: the user stays after it.
- **`revert` after the act** does not run when the act ends the batch (`throw` in a procedure). `begin catch revert; throw; end catch` works after a `throw`, but not after a failed conversion (3930). `exec ('...') as user = '...'` goes back by itself in every case tried, so the message and the docs name it.
- **Not breaking.** Verified with the package DbLive.MSSQL 2.0.0: a test without `revert` failed itself with `... the session is in the kill state` (2.0.0 asks for the transaction after every test, on the killed session), and so did a migration with every `TransactionWrapLevel`, AfterDeploy and a code file. So a script that fails now failed before.
- The comment of `GetEndTestGuardSql` explained the conditional rollback of 1009 with this problem. The condition stays, the reason is now only that the scope rolls the transaction back.

## Result
- `MsSqlDA`: every query after a script (`ReadStateAfterScriptAsync`) ends with the check (`CheckUserSql`), after an error of the script with `revert` instead (`RevertUserSql`). `RevertUserAsync` repairs the session.
- `DbLiveUserNotRevertedException` (internal) has the message. `CodeItemDeployer` does not retry a code file that fails with it. A code file whose error skipped its `revert` is retried, also in the deployment transaction.
- `UnitTestItemRunner` did not change: a test fails with the message of the exception.

Tests: `ScriptLeavesUserTests` (new, 17 cases; 14 of them fail without the change; run on SQL Server 2025 and 2017), `CodeItemDeployerTests`. It replaces `Test_that_does_not_revert_its_execute_as_does_not_break_the_next_test` of `SqlTestTransactionTests`. The statements were run on Azure SQL with SqlClient alone, not through DbLive.
