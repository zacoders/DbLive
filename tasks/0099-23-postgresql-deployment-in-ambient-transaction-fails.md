---
type: bug
priority: medium
created: 2026-12-26
---
# PostgreSQL: a deployment inside the application's own `TransactionScope` is rolled back at the commit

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
Without a transaction of the application nothing changes. With one, verified on `postgres:19` with Npgsql 10.0.1, without DbLive:

| Reload | The commit | An enum created in the transaction, read after the commit |
| --- | --- | --- |
| In the transaction, three connection strings (now) | fails, `55000` | |
| In the transaction, one connection string (2.0.0) | works | works |
| At once, in `TransactionScopeOption.Suppress` | works | **fails**, `InvalidCastException: Reading as 'System.Object' is not supported ...` |
| In `Transaction.TransactionCompleted`, when it was committed, in `Suppress` | works | works |

So `Suppress` alone is not enough: the other session does not see the types before the commit, and the next deployment has nothing to reload them for.

- [ ] With `Transaction.Current` set, reload in `TransactionCompleted`, for all three connection strings
- [ ] To check: where an error of the reload goes in that event. Now `DeployAsync` throws it and logs what to do (`DbLive.OnDeployedAsync`).
- [ ] Is a deployment inside a transaction of the application supported at all? The docs do not mention it. If it is not, the other way is an error at the start of `DeployAsync`, before anything is deployed, as for `Enlist=false`. That would be a breaking change.

## Docs to update
- `docs/llms-full.txt` §10 and §11.2: a deployment inside a `TransactionScope` of the application, supported or not; §11.1 (`SetDbConnection`, the reload of the types)
- `docs/deployment/index.md` ("A deployer")

## Done when
- [ ] The question is answered
- [ ] A deployment in a `TransactionScope` of the application is committed, and an enum that it created is read after the commit, with a test; or it fails at the start with an error that says why, with a test
- [ ] Docs updated

## Notes
- Follows from the same cause, not run: when the application also opens a connection of its own in that transaction, the commit fails too, whatever happens to the reload. DbLive connects with another connection string there (`Pooling=false`, `No Reset On Close=true`), so there are two sessions; in 2.0.0 both had the same string and shared one. The string of the user would not do with Npgsql 11, which resets a pooled session inside the transaction (0099-17-02). This speaks for the error at the start.
- If the deployment works again as in 2.0.0, the release note is `None.`: the regression was never released.
