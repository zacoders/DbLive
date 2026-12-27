---
type: feature
priority: medium
created: 2026-12-27
---
# A SQL test deployed as code or as a migration stops the deployment

## Problem
Found while working on 1001.

A test in `Code/` whose name is not the name of a test is a code object. DbLive deploys it, and the rows it inserts stay in the database, in production too. Verified on SQL Server 2025 and PostgreSQL 19 with a test that inserts a row and ends with `select 'rows' as assert`: under `Code/get_user_test.sql`, `Code/GetUserTests.sql` and `Migrations/002.users-check.sql` the deployment passes and the row is there.

1001 makes most wrong names an error, but not these: `get_user_test.sql`, `test_get_user.sql`, `GetUserTests.sql`. An agent writes them by the habit of Python, Go and C#, and in PostgreSQL projects names have underscores anyway. A rule for the name cannot decide: `get_blood_test.sql` can be a real function.

Nothing finds it: the test is not in the test run, and a missing test is not a failure.

## Where
- `src/DbLive.MSSQL/MsSqlDA.cs`: `ExecuteBatchesAsync`
- `src/DbLive.PostgreSQL/PostgreSqlDA.cs`: `ExecuteCommandAsync`

Both run a script with `ExecuteNonQueryAsync` and do not look at its result sets.

## Fix
**What the script returns decides, not its name.** Every SQL test has a result set whose first column is `assert` or `expect` (rule 8 of `docs/llms-full.txt`), and no other script has a reason to return one. A script that returns it fails with an error that names the file and says how a test is named: `<name>.test.sql`, or any name in `Tests/`.

- The transaction of the script is rolled back, so nothing of the test stays.
- It is found before the release: `[SqlFact]` and `[SqlDeployFact]` deploy the project to a test database first, so the first `dotnet test` fails.
- Tried in a prototype on both engines: a reader in place of `ExecuteNonQueryAsync`, which reads all result sets and looks at the name of the first column. The three files above fail and leave no row; a code file with an ordinary `select` is deployed (verified).

Limits:
- A script without a transaction of DbLive (`TransactionWrapLevel: None`, AfterDeploy, In-Memory OLTP on SQL Server) fails too, but what it committed stays.
- Test data under a wrong name has no assert, so it is not found. 1001 finds `Code/setup.sql` by its name.

Open questions:
- [ ] Which scripts? Proposal: all that DbLive deploys, that is code, migrations, breaking scripts, BeforeDeploy and AfterDeploy.
- [ ] In 3.0.0? Proposal: yes, with 1001. A project with such a file does not deploy after the upgrade.
- [ ] A code file that fails this way is not retried in the next round: it fails the same way every time. Proposal: yes, as a file that ends its transaction.

To check while working:
- the errors and the timeout of a script stay the same with a reader: an error after the first result set comes only when the reader moves on;
- a script that returns many rows is not slower in a way that matters;
- `setup.test.sql` runs through the same methods: an assert in it should fail with a message of its own, or stay as it is.

## Docs to update
- `docs/llms-full.txt`: §0 (rule 8), §6, §8.1, §17
- `docs/unit-testing/index.md`, `docs/deployment/code.md`

## Done when
- [ ] The open questions answered by the maintainer
- [ ] A test under a wrong name fails the deployment on SQL Server and PostgreSQL and leaves no row, with integration tests
- [ ] The message names the file and the right name
- [ ] The errors and timeouts of scripts are as before
- [ ] Docs updated

## See also
- `1001-one-file-name-format.md`: the wrong names that the name alone shows
