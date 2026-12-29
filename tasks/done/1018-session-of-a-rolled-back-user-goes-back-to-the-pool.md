---
type: bug
priority: medium
created: 2026-12-29
closed: 2026-12-29
---
# SQL Server: a script that creates a user, runs as it and rolls back breaks the next script or deployment

## Release note
None. The release note of 1011, which is not released yet, says it already: a SQL test that ends with an error does not break the next test.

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
Decision of the maintainer, 2026-12-29: go back to the user and read the state again, do not end the session because of the number of the error.

- Msg 916 from the first statements after a script: `revert`, then the same statements again. The session is fit for the next script then, and the message comes from the real state of the transaction.
- Add 15589 to `IsUserNotRevertedError`.
- When the state cannot be read at all, end the session with `EndSessionAsync`. Not when the connection is broken already.
- [x] Msg 916 has other causes too (a script that ends with `use` of a database that the login may not open). Is the message about the user right for all of them, or only when the script ended its transaction? The question is gone: the number does not choose the message. A `use` of such a database fails in the script itself and changes nothing (verified). When the user of the connection lost its access, the second read fails with 916 too, and that error is right.

## Docs to update
- `docs/llms/running-tests.txt` §8.2: Msg 916 of a test that goes on as the user, `revert with cookie`
- `docs/llms/test-failures.txt` §17.2: a row for Msg 916
- `docs/llms/deployment.txt` §10, `docs/deployment/migrations.md` ("EXECUTE AS and REVERT"): `REVERT WITH COOKIE`

## Done when
- [x] After each script of the two tables the next test passes and a deployment in the same process runs; integration tests
- [x] The test of the example still passes
- [x] A script with `with cookie` and without `revert` fails with the message about the user, a test and a migration
- [x] A migration fails with `MigrationDeploymentException` and the name of its file
- [x] The question above is answered
- [x] The tests of 1011 and 1017 pass, on SQL Server 2017 too

## Notes
- Cause, verified with SqlClient alone: after the rollback of the `create user`, the first statement on the session fails with Msg 916, whatever it is.
- `with cookie` and an error that the test expects works: the test passes, and so does the next one (verified).
- A `revert` in a `catch` of the test helps in the example (verified), but the test passes without it, so nobody looks for it.

All of 2026-12-29, with SqlClient 6.1.8 and SQL Server in Linux containers:

- **After Msg 916 `revert` works** (2017 and 2025): the next statement runs as the user of the connection, and the reset of the pool does not kill the session. Without `revert` every statement that checks the user fails with 916, not only the first one; a `select 1` does not check it.
- **The table above is not exact in two places.** A test without an error, `rollback` and then a `select`, fails with 916 in its own `select`, so that error stays; without a `select` after the `rollback` it fails with the message about the ended transaction. The migration failed with `MigrationDeploymentException` and Msg 916 before the fix too; the plain `SqlException` came from the deployment after it.
- **The check of 1011 crashed the server.** `revert with cookie = 0x00` after `execute as ... with cookie into @c` ends the process of SQL Server with `Stack Overflow`, not every time:

  | Cookie | 2017 | 2022 | 2025 |
  |---|---|---|---|
  | `0x00` | 15 428 times, no crash | crash after 15 | crash after 21 to 221, in 9 of 12 runs |
  | `cast(0x00 as binary(50))` | 2 431 times, no crash | 18 077 times, no crash | 38 157 times, no crash |

  A real cookie has 50 bytes. `null`, an empty cookie and zeros of 2 to 8000 bytes did not crash 2025 either. Why one byte does is not known. DbLive ran the check after every script, so a migration that left such a user could take down the server. No released version has it.
- **Not taken: `revert` before the next script instead of after this one.** It comes too late: SqlClient asks for the reset when it takes the session from the pool, the reset runs before the first statement and kills the session (Msg 596; in a `TransactionScope` `Open` fails already). `Connection Reset=false` is not supported. Another `Open` gets a good session, but a test would lose the data of its `setup.test.sql`, every connection of DbLive would need the retry, and the connections of the application would not have it.
- `set noexec on` after the `rollback`: SQL Server still fails with 916, but does not run the `revert`, so the settings are turned off first.
- Azure SQL Database was not tried.

## Result
- `MsSqlDA.TryReadStateAsync` goes back to the user of the connection after Msg 916 and reads the state again; `ReadStateAfterScriptAsync` ends the session when it cannot read the state. The second part has no test of its own.
- `CheckUserSql` uses a cookie of 50 bytes, and Msg 15589 means a user that the script left.
- Tests: `ScriptLeavesUserTests`, five new ones (nine cases), and `with cookie` in all the cases of 1011. Eight of the nine fail without the change. The class was run on SQL Server 2017, 2022 and 2025, all of `DbLive.MSSQL.Tests` on 2025.
