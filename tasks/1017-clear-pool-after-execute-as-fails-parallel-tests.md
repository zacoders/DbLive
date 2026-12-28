---
type: bug
priority: low
created: 2026-12-28
---
# SQL Server: a test that cannot go back from `execute as` fails the tests that run next to it

## Problem
Found by the code review of 2026-12-28, in the change of 1011. Reproduced by the review on SQL Server 2022: three correct tests failed.

When a script leaves another user and `revert` cannot go back from it, `RevertUserAsync` calls `SqlConnection.ClearPool`. That also drops the sessions that the transactions of other running tests keep in the same pool. The next connection of such a test gets a new session instead of the session of its transaction, and the test fails:

```text
Implicit distributed transactions have not been enabled. ...
```

It needs two tests at the same time:
- **Test A** runs `execute as user = 'U1' with no revert`, or `use` after `execute as`. It can be a test that passes, because it expects an error (`expect`).
- **Test B**, a correct one, has a `setup.test.sql`: the setup file and the test are two connections in one transaction, and the pool is cleared before the second one opens.

| Tests run by | What the user sees |
|---|---|
| `RunAllTestsAsync` or `[SqlDeployFact]`, `NumberOfThreadsForTestsRun` above 1 | B runs again alone and passes. The log has a warning with an error that does not name A, and the run takes longer |
| A test framework that calls `RunTestAsync` in parallel on one database (`MethodLevel` of MSTest) | B fails: there is no second run |
| `[SqlFact]`, or one thread (the default) | Nothing: no test runs next to another one |

Both statements are rare in a test, and tests run one at a time by default, so the priority is low.

## Where
- `src/DbLive.MSSQL/MsSqlDA.cs:522`, `RevertUserAsync`: `SqlConnection.ClearPool`
- `src/DbLive/Deployers/Testing/UnitTestsRunner.cs:42`: which tests run alone
- `src/DbLive/Deployers/Testing/SchemaChangeDetector.cs`: finds them by their text

A deployment is not affected (read in the code): files run in parallel only without a deployment transaction, and each file then has its transaction on one connection.

## Fix
`RunAllTestsAsync` runs a test alone when its text, or the text of its `setup.test.sql`, has `execute as`, as it already does for a test that changes database objects. The text is enough: an `execute as` inside a procedure ends with the procedure (1011). A test with `exec ('...') as user = '...'`, the form that the docs recommend, does not have these words next to each other and stays parallel.

- [ ] Do parallel calls of `RunTestAsync` need the fix too? The change above does not help them. The docs already tell MSTest users to run the SQL tests of a class one at a time, because of deadlocks. A way that would cover them: a test with `execute as` gets a connection pool of its own (a connection string that differs, for example in `Workstation ID`), and only that pool is cleared. Not tried.

## Docs to update
- `docs/llms/running-tests.txt` §8.2 ("In parallel", step 2)
- `docs/unit-testing/index.md` ("Tests that change database objects run alone")
- `docs/llms/files-and-settings.txt` §9.2 (`NumberOfThreadsForTestsRun`)
- `docs/llms/exceptions.txt` §17.1 (`Implicit distributed transactions have not been enabled`): name this cause, if parallel `RunTestAsync` calls keep it

## Done when
- [ ] With several threads, correct tests with a `setup.test.sql` pass in their first run next to a test with `with no revert` and one with `use` after `execute as`; an integration test in `SqlTestsInParallelTests` that finds no `FAILED` in the log
- [ ] A unit test of the words: `execute as` in the test and in `setup.test.sql`, not `exec ('...') as user`
- [ ] The question above is answered
- [ ] Docs updated

## Notes
- 1011 is not released yet (the last release is 2.0.0). When this is fixed before the release, check its release note: it says that a SQL test that ends with an error does not break the next test any more.
- `ClearPool` stays for the session itself: without it SQL Server kills the session when the next test gets it (1011).
