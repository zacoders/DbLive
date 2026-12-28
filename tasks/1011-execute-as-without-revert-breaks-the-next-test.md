---
type: bug
priority: low
created: 2026-12-28
---
# SQL Server: a test with `execute as` and no `revert` breaks the next test when its transaction was rolled back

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
Not decided. What was tried with SqlClient alone:

- `revert` in the query after the test helps. Not after `use <another database>` in the test: `revert` fails with error 15199, and the next session is killed. Nested `execute as` failed too.
- Not tried: take the connection out of the pool (`SqlConnection.ClearPool`) when the user after the test is another one than before it.

Questions:
- [ ] Repair the session, or fail the test with a message that says to add `revert`?

## Docs to update
- `docs/llms/running-tests.txt` §8.2 and `docs/unit-testing/index.md`, when a test has to end with `revert`

## Done when
- [ ] The next test passes, or the test without `revert` fails and says why; an integration test for a rollback in the code under test and for a transaction left open
- [ ] The same for `setup.test.sql`
- [ ] Checked for a deployment script that does not revert
- [ ] Docs updated
