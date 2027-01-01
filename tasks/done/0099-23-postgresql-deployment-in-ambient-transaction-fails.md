---
type: bug
priority: medium
created: 2026-12-26
closed: 2026-12-26
breaking: true
---
# PostgreSQL: a deployment inside the application's own `TransactionScope` is rolled back at the commit

## Release note
**`DeployAsync`, `RunAllTestsAsync` and `RunTestAsync` fail inside a `TransactionScope` of your code**, with a `NotSupportedException`, before they connect. DbLive opens and commits its transactions itself. On SQL Server such a deployment failed before as well, with `Implicit distributed transactions have not been enabled`. On PostgreSQL it worked with some settings only, and a second deployment that started before your commit could apply the same migration again. A SQL test passed, and its rollback aborted your transaction.

Move the call out of the `TransactionScope`. For one transaction around the whole deployment set `"TransactionWrapLevel": "Deployment"` in `settings.json`.

## Problem
Found by a code review of the branch before 3.0.0. A regression: it works with DbLive 2.0.0.

After a deployment `OnDeployedAsync` reloads the types of the database for up to three connection strings: the one of DbLive (0099-21), the one of its transactions (0099-17-02) and the one of the user. When the application calls `DeployAsync` inside its own `TransactionScope`, `Transaction.Current` is still set there. Each connection string then enlists a session of its own, and the commit becomes a two-phase commit, which PostgreSQL has off by default.

Verified on `postgres:19` with Npgsql 10.0.1. The database was deployed once before, `settings.json` has `"TransactionIsolationLevel": "Serializable"`. The application opens a `Serializable` `TransactionScope`, calls `DeployAsync(DeployParameters.Default)` with one new migration, then `scope.Complete()`:

- 2.0.0: committed, the new table exists.
- This branch: `TransactionAbortedException` with `55000: prepared transactions are disabled`, and the migration is gone. `DeployAsync` itself reported success.

## Where
- `src/DbLive.PostgreSQL/PostgreSqlDA.cs:149`: `OnDeployedAsync`
- `src/DbLive.PostgreSQL/PostgreSqlDA.cs:140`: `CreateConnection`, the connection string of a transaction differs from the one of the user

## Fix
Decided by the maintainer on 2026-12-26: no outer transactions at all, the transactions are set inside DbLive only. `DeployAsync` fails at its start.

- [x] `DeployAsync` fails with `NotSupportedException` when `Transaction.Current` is set, before it connects
- [x] The same for `RunAllTestsAsync` and `RunTestAsync`: the rule holds for them too, and a test that passed aborted the transaction of the caller (see the Notes)
- [x] Is a deployment inside a transaction of the application supported at all? No (maintainer, 2026-12-26).

Not taken: the reload of the types in `TransactionCompleted`, the first proposal. It would bring back the behavior of 2.0.0 with the migration that is applied twice (see the Notes), an error of the reload would have no caller to go to, and a connection of the application in the same transaction would still fail the commit.

The proposal was based on this. Without a transaction of the application nothing changes. With one, verified on `postgres:19` with Npgsql 10.0.1, without DbLive:

| Reload | The commit | An enum created in the transaction, read after the commit |
| --- | --- | --- |
| In the transaction, three connection strings (now) | fails, `55000` | |
| In the transaction, one connection string (2.0.0) | works | works |
| At once, in `TransactionScopeOption.Suppress` | works | **fails**, `InvalidCastException: Reading as 'System.Object' is not supported ...` |
| In `Transaction.TransactionCompleted`, when it was committed, in `Suppress` | works | works |

So `Suppress` alone is not enough: the other session does not see the types before the commit, and the next deployment has nothing to reload them for.

## Docs to update
- `docs/llms-full.txt` §8.2 (the checks of `RunAllTestsAsync`), §10 ("No transaction around DbLive"), §11.2, §11.4, §12 (before step 1), §17 (a row for the error)
- `docs/deployment/index.md` ("A deployer"), `docs/unit-testing/index.md` (the checks of `RunAllTestsAsync`), `docs/project/configuration.md` ("Choosing a transaction level")

## Done when
- [x] The question is answered
- [x] A deployment in a `TransactionScope` of the application fails at the start with an error that says why, with a test on both providers
- [x] Docs updated

## Notes
- Follows from the same cause (verified on 2026-12-26): when the application also opens a connection of its own in that transaction, the commit fails too, whatever happens to the reload. DbLive connects with another connection string there (`Pooling=false`, `No Reset On Close=true`), so there are two sessions; in 2.0.0 both had the same string and shared one. The string of the user would not do with Npgsql 11, which resets a pooled session inside the transaction (0099-17-02). This speaks for the error at the start.
- 2026-12-26, verified on `postgres:19` with Npgsql 10.0.1, a deployment in a `Serializable` scope of the application:
  - 2.0.0, a second deployment that starts between `DeployAsync` and the commit: **the migration is applied twice**. The deployment lock is released when `DeployAsync` returns, before the commit.
  - 2.0.0 and this branch, default settings (`ReadCommitted`) and a new migration: `ArgumentException`, the scope has a different isolation level. A `ReadCommitted` scope fails the same way in the self-deployment, which is always `Serializable`.
  - This branch, nothing to deploy: the commit fails as well, so the application loses its own changes.
  - This branch, a scope without `TransactionScopeAsyncFlowOption.Enabled` (the default): the deployment loses the transaction at an `await`. The application rolled back, the migration stayed.
- 2026-12-26, verified on SQL Server 2025, 2.0.0 and this branch: every deployment in a scope of the application fails with `Implicit distributed transactions have not been enabled`.
- 2026-12-26, verified on `postgres:19`, this branch: `RunAllTestsAsync` and `RunTestAsync` in a `Serializable` scope pass, and the commit of the application fails with `TransactionAbortedException`: the scope of the test joins the transaction and is never completed. 2.0.0 opens the scope of a test the same way (from the code).
- 2026-12-26, verified on `postgres:19`: a call in `TransactionScopeOption.Suppress` inside the scope works, also with the default settings.
- The check runs before the first `await`, so it also finds a scope without `TransactionScopeAsyncFlowOption.Enabled`.
- `NotSupportedException`, as for `Enlist=False`: one type for what `DeployAsync` does not support at its start.

## Result
- `OuterTransaction.ThrowIfPresent` (`src/DbLive/Common`), called first in `DbLive.DeployAsync`, `DbLiveTester.RunAllTestsAsync` and `DbLiveTester.RunTestAsync`. `PostgreSqlDA.OnDeployedAsync` is unchanged: without an outer transaction its three connections are separate.
- Tests: `DbLiveTests` (a scope with and without async flow, a suppressed one), `DbLiveTesterTests` (both methods), `OuterTransactionTests` in `DbLive.PostgreSQL.Tests` and `DbLive.MSSQL.Tests`: the deployment fails, creates nothing, and the application can commit its transaction.
- Runs: the solution (`Category!=LocalOnly`), 1417 tests in 8 projects, and `mkdocs build --strict` pass. `DbLive.PostgreSQL.Tests` (154) on Npgsql 11.0.0: in the first run `TransactionTimeoutTests.Setup_and_test_that_each_fit_into_UnitTestItemTimeout_pass_together` failed, its message was not kept; the second full run and five more runs of the class passed. The test sleeps 2 seconds under a limit of 3, and a build ran at the same time, so the load of the machine is the likely cause.
