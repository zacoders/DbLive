---
type: bug
priority: medium
created: 2026-12-29
---
# SQL Server: a script that creates a user, runs as it and rolls back breaks the next script or deployment

## Problem
Found by the code review of 2026-12-29. Verified on SQL Server 2025.

1011 and 1017 go back from `EXECUTE AS` after a script, or end the session. One case is left: the user was created in the transaction that the script rolled back. The session then runs as a user that does not exist any more, and DbLive gives it back to the pool. SQL Server kills it when the next one gets it:

```text
Cannot continue the execution because the session is in the kill state.
```

This test passes, and what runs after it fails:

```sql
create user TU without login;
grant execute to TU;
execute as user = 'TU';

select 'error' as expect, 'boom' as message;

exec dbo.RollsBack; -- its catch block: if @@trancount > 0 rollback; throw;
```

| What gets the session | Result (verified) |
|---|---|
| The next SQL test | Fails, though it is correct. The one after it passes |
| `DeployAsync` in the same process | Fails with a plain `SqlException` in `DbLiveInstalledAsync`, before any script |
| A C# test that opens a connection of its own with the same connection string | Fails |

The same when `setup.test.sql` creates the user, and with `set xact_abort on` and `throw` in the test instead of the procedure (verified). The release note of 1011 promises the opposite: "A SQL test that ends with an error does not break the next test any more."

In the same situation the script itself can fail with an error that does not say what is wrong (verified):

| Script | Error now | Expected |
|---|---|---|
| Test without an error: `create user`, `execute as user`, `rollback` | `The server principal "S-1-9-3-..." is not able to access the database ... under the current security context.` (Msg 916). The next test fails too | The message about the user, or the one about the ended transaction |
| Migration: `create user`, `execute as user`, `rollback` | `SqlException` with `... the session is in the kill state.`, without the name of the file | `MigrationDeploymentException` with the same message |
| Test or migration: `execute as user = '...' with cookie into @c` without `revert`, no rollback needed | `Cannot revert the current security context because the cookie is invalid.` (Msg 15589). After a test the next one fails too | `The script did not go back to its user: ...` |

`exec ('...') as user = '...'`, the way of the docs, is not affected (verified).

## Where
`src/DbLive.MSSQL/MsSqlDA.cs`:
- `IsUserNotRevertedError` (line 506) knows 15591, 15199 and 15196, not 916 and 15589.
- `TryReadStateAsync` (line 619) handles these errors only after its first result set (line 646). Msg 916 comes before it, from `ExecuteReaderAsync`, so `ReadStateAfterScriptAsync` never reaches `RevertUserAsync` and `EndSessionAsync`.
- `TryEndTransactionGuardAfterErrorAsync` (line 863) and `TryRollbackAsync` (line 881) swallow the error with `catch (Exception)`. The session goes back to the pool, and nothing tells it.

## Fix
- When the first statements after a script fail, end the session with `EndSessionAsync`: its state is not known. Not when the connection is broken already.
- Add 15589 and 916 to `IsUserNotRevertedError`, for the message.
- [ ] Msg 916 has other causes too (a script that ends with `use` of a database that the login may not open). Is the message about the user right for all of them, or only when the script ended its transaction?

## Docs to update
Probably none: `docs/llms/running-tests.txt` §8.2 already says that the next test runs. Check `docs/llms/deployment.txt` §10 and the row in `docs/llms/test-failures.txt` for `with cookie`.

## Done when
- [ ] After each script of the two tables the next test passes and a deployment in the same process runs; integration tests
- [ ] The test of the example still passes
- [ ] A script with `with cookie` and without `revert` fails with the message about the user, a test and a migration
- [ ] A migration fails with `MigrationDeploymentException` and the name of its file
- [ ] The question above is answered
- [ ] The tests of 1011 and 1017 pass, on SQL Server 2017 too

## Notes
- Cause, verified with SqlClient alone: after the rollback of the `create user`, the first statement on the session fails with Msg 916, whatever it is.
- `with cookie` and an error that the test expects works: the test passes, and so does the next one (verified).
- A `revert` in a `catch` of the test helps in the example (verified), but the test passes without it, so nobody looks for it.
