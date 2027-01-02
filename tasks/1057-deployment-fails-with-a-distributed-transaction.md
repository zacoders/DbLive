---
type: bug
priority: medium
created: 2027-01-01
---
# SQL Server: a deployment failed once with "This platform does not support distributed transactions"

## Problem
Found while working on 1052: one test of 390 failed in the first attempt of the release run of 3.0.0 ([53145133979](https://github.com/zacoders/DbLive/actions/runs/53145133979)). It passed in all other attempts of that day. The cause is not known.

`ScriptLeavesUserTests.Migration_fails_and_is_not_applied(level: "Deployment")`, the last of its eight scripts, `other-database`:

1. A migration runs `execute as login = 'sa'; use tempdb;` without `revert`. It fails with `DbLiveUserNotRevertedException`, as it should.
2. The migration is corrected, and the next `DeployAsync` in the same process fails in the self-deployment:

```text
System.PlatformNotSupportedException : This platform does not support distributed transactions.
   at System.Transactions.Transaction.Promote()
   at Microsoft.Data.SqlClient.SqlInternalConnection.EnlistNonNull(Transaction tx)
   at Microsoft.Data.SqlClient.ConnectionPool.WaitHandleDbConnectionPool.PrepareConnection(...)
   at Microsoft.Data.SqlClient.ConnectionPool.WaitHandleDbConnectionPool.TryGetConnection(...)
   at Microsoft.Data.SqlClient.ConnectionPool.WaitHandleDbConnectionPool.WaitForPendingOpen()
   at DbLive.MSSQL.MsSqlDA.GetMinDbLiveLibVersionAsync() in MsSqlDA.cs:line 166
   at DbLive.SelfDeployer.DbLiveSelfDeployer.DeployAsync() in DbLiveSelfDeployer.cs:line 46
```

It is the Linux form of `Implicit distributed transactions have not been enabled` (1017): the second connection of a transaction got another session from the pool than the first one, so the transaction became a distributed one. The first connection, `DbLiveInstalledAsync`, had worked just before.

The deployment stopped before any change in the database, and running it again should help. So it does no harm, but it fails a release for no reason that the user can see. It is not known whether it needs a script that left its user.

## Where
- `src/DbLive/SelfDeployer/DbLiveSelfDeployer.cs:34-67`: several connections in one transaction. 2.0.0 does the same
- `src/DbLive.MSSQL/MsSqlDA.cs:587`, `EndSessionAsync`: ends the session of the script that left its user. New in 3.0.0 (1011, 1017)

## Fix
- [ ] Find out why the pool did not give back the session of the transaction. Ideas, none of them tried:
  - Did `EndSessionAsync` call `ClearPool` in this run? It does so when the connection is still open after the reset. The log of the test does not say it. `ClearPool` runs before the next transaction begins, so it does not explain the error by itself.
  - Read in the code of SqlClient when a connection that is closed in a transaction does not go to the pool of the transaction.
- [ ] Reproduce it on a runner of GitHub, where it happened: this test in a loop, without other tests next to it, and with a log of `ClearPool`.
- [ ] When the cause stays unknown: is one connection for the self-deployment the right fix? It would not ask the pool a second time. The same pattern is in a migration with its row and in the deployment transaction, so it would cover one place of several.

## Docs to update
- `docs/llms/exceptions.md`, the row `Implicit distributed transactions have not been enabled`: add the text of Linux, `This platform does not support distributed transactions.` The docs do not have it, and users meet it in containers and in CI

## Done when
- [ ] The cause is known, or the notes say what was tried and why the task is closed without it
- [ ] If there is a fix: a test that fails without it
- [ ] Docs updated

## Notes
- **Not reproduced**, 2027-01-01: the code of `main` in a Linux container, 4 copies at a time, 1 processor for the tests and 1 for SQL Server each (17.0.5065.9, Ubuntu 24.04), only the three cases of this test, its eight scripts repeated 6 times. About 530 scripts ran without this error. Three cases stopped early because the server did not accept a connection in time, which is a limit of that setup.
- In these runs DbLive ended a session 169 times. Each time the reset broke the connection with Msg 596, and `ClearPool` was never called.
- **No load and no other test in the failed run** (the times in its log): the other test projects had ended 1:45 before, and the other tests of the project 20 seconds before, except those of this class, which run one after another. The test was 6 seconds old, and it has a database of its own, so also a connection pool of its own. So neither another test nor a pool that got old is the cause, and the limited processor of the attempt above was not the right condition.
