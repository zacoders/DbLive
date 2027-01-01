---
type: feature
priority: medium
created: 2026-12-27
closed: 2026-12-27
breaking: true
---
# A SQL test deployed as code or as a migration stops the deployment

## Release note
**A SQL test under a wrong name stops the deployment.** `Code/get_user_test.sql` and `Code/GetUserTests.sql` have the names of code objects, `Migrations/002.users-check.sql` the name of a migration. Before, DbLive deployed such a test without a message: it never ran as a test, and the rows it inserts stayed in the database, in production too. Now a deployed script that returns a result set whose first column is `assert` or `expect`, which only a test does, fails with an error that names the file: `The script is a SQL test: ...`.

To upgrade, build and run the tests, or deploy to a test database: both find these files. A project without them has nothing to do.

- Rename the file to `<name>.test.sql`, or move it to the `Tests` folder. Then look for the rows that the test left in your databases.
- A migration that is applied already does not run there again, but it fails on every new database, so in your tests. Take the test out of it (leave `select 1;` when nothing else is in it), and deploy once with `RepairMigrationChecksums = true` to each database where it is applied.
- A script that is not a test and has such a column: give the column another name.

More: https://zacoders.github.io/DbLive/unit-testing/#a-test-under-a-wrong-name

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

- **Every script that DbLive deploys is checked**: code, migrations, breaking scripts of both folders, BeforeDeploy and AfterDeploy (maintainer, 2026-12-27).
- The transaction of the script is rolled back, so nothing of the test stays. Code files and migrations have one by default; the others are under "Limits".
- A code file that fails this way is not retried in the next round, as a file that ends its transaction: it fails the same way every time.
- It is found before the release: `[SqlFact]` and `[SqlDeployFact]` deploy the project to a test database first, so the first `dotnet test` fails.
- Tried in a prototype on both engines: a reader in place of `ExecuteNonQueryAsync`, which reads all result sets and looks at the name of the first column. The three files above fail and leave no row; a code file with an ordinary `select` is deployed (verified).

Limits:
- A script without a transaction of DbLive (a breaking script of the Code folder, BeforeDeploy, AfterDeploy, `TransactionWrapLevel: None`, a code file with In-Memory OLTP on SQL Server; §10) fails too, but what it committed stays. The test database shows it before the release.
- Test data under a wrong name has no assert, so it is not found. 1001 finds `Code/setup.sql` by its name.

Questions:
- [x] Which scripts? All that DbLive deploys (maintainer, 2026-12-27).
- [x] In 3.0.0? Yes, with 1001 (maintainer, 2026-12-27). A project with such a file does not deploy after the upgrade.

To check while working:
- [x] the errors and the timeout of a script stay the same with a reader: an error after the first result set comes only when the reader moves on. They do not on SQL Server, so only a script with the word `assert` or `expect` gets a reader (Notes);
- [x] a script that returns many rows is not slower in a way that matters;
- [x] `setup.test.sql` runs through the same methods: an assert in it should fail with a message of its own, or stay as it is. It stays: the file is not deployed, and the docs say that its result sets are ignored.

## Docs to update
- `docs/llms-full.txt`: §0 (rule 8), §5.3, §5.5, §6, §6.1, §7, §8.1, §17
- `docs/unit-testing/index.md`, `docs/deployment/code.md`, `docs/deployment/migrations.md`, `docs/project/structure.md`, `docs/project/configuration.md`

## Done when
- [x] The open questions answered by the maintainer
- [x] A test under a wrong name fails the deployment on SQL Server and PostgreSQL and leaves no row, with integration tests
- [x] The same for a migration, a breaking script of each folder, a BeforeDeploy and an AfterDeploy script; without a transaction of DbLive the deployment fails, and what the script committed stays
- [x] The message names the file and the right name
- [x] The errors and timeouts of scripts are as before
- [x] Docs updated

## Notes
- 2026-12-27: the maintainer keeps the way of "Fix", by what the script returns: the change is small, a reader in place of `ExecuteNonQueryAsync`.
- 2026-12-27: the problem on HEAD (703adbd), SQL Server 2025 and PostgreSQL 19, the same on both (verified):

    | File | Result |
    |---|---|
    | `Code/get_user_test.sql`, `Code/GetUserTests.sql`, `Migrations/002.users-check.sql`, `AfterDeploy/users-check.sql` | deployed, the row of the test stays |
    | a test with `expect` in `Code/`, whose act raises the error | the deployment fails with the error of the act, nothing says that the file is a test |
    | a test in `Code/` that fails before its assert, as one without the data of its `setup.test.sql` does | the same |

    The check finds the second one, `expect` comes before the act. It does not find the third: the script fails before it returns the assert, so its error stays as it is.
- 2026-12-27: **a plain reader loses errors on SQL Server** (verified with Microsoft.Data.SqlClient 6.1.8). `ExecuteNonQueryAsync` reads the script to its end and throws all errors in one exception. A reader throws at the first error after a result set, and the others are lost. The script `select; <error 547>; select; raiserror; insert`:

    | How | Errors |
    |---|---|
    | `ExecuteNonQueryAsync` | 547, 50000, 3621 |
    | reader, up to the first exception | 547 |
    | reader that calls `NextResultAsync` again after an exception | 547, 50000 |

    - A reader that goes on after an exception would have to collect the errors of all of them. Only 3621, "The statement has been terminated", is missing then. Decided below: such a reader is not needed.
    - Without a result set before the error both give the same errors. The rows that the script left were the same in every case: the server runs the script to its end.
    - The errors come in several `SqlException`, and `DbLiveSqlException`, `GetSqlServerError` and `IsCaughtUncommittableError` take one. A timeout and a broken connection end the loop.
- 2026-12-27: a reader is not slower: 2,000,000 rows take about 1.3 s both ways on SQL Server (verified).
- 2026-12-27: **the timeout of a plain reader is not the one of the script on SQL Server** (verified, Microsoft.Data.SqlClient 6.1.8): it starts again on every result set. A script of three parts of 2 seconds, each with a result set, ran 5.9 s to its end with a timeout of 3 s; `ExecuteNonQueryAsync` stopped it at 3 s, and so does a reader with a token that is cancelled at that time. SQL Server keeps a small result set until the end of the batch, so the parts need `raiserror ... with nowait` to show it.
- 2026-12-27: **so a reader is not for every script**: only a script, on SQL Server a `GO` batch, with the word `assert` or `expect` in its text gets one. The result sets still decide. Every other script runs with `ExecuteNonQueryAsync`, with the errors and the timeout it had. PostgreSQL has the same rule, so that the docs have one.
    - Not found: a column that a called procedure or function names.
    - A script with the word that is no test and fails after a result set gives its first error only on SQL Server. To collect all of them, `DbLiveSqlException` would have to be built from several `SqlException`: not worth it for such a script.
- 2026-12-27: the script runs to its end before the error, as with `ExecuteNonQueryAsync`: SQL Server does not wait for the reader, so a stop at the result set would leave another part of the script each time.
- 2026-12-27: on PostgreSQL a test between `BEGIN` and `ROLLBACK` fails with `The script ended the transaction ...` first, as any script that ends the transaction of DbLive; without them it fails as a test.
- 2026-12-27: an applied migration with a test in it, which DbLive 2 deployed, does not run again in production and fails on every new database. The release note and §17 say what to do.

### Another way considered
**By the text of the script, before it runs**: a regular expression that finds `'rows' as assert`, `assert = '...'`, `'error' as expect`, with the known values of an assert.
- For it: nothing of the test runs, also in a script without a transaction of DbLive; the third test of the first table gets a clear message too; the providers do not change. On the 162 `.sql` files of the repository it finds all 35 tests and none of the other 127 (verified). None of those has the word `assert` or `expect` at all, so this says little about false alarms.
- Against it: it is a guess. A comment or the body of a procedure with such a line stops a correct deployment, and an unusual spelling is not found. It must look only at the scripts that are about to run, not at the whole project: an applied migration cannot be renamed.

## Result
A deployed script that returns the result set of a SQL test fails, on both providers.

- **The check**: `SqlTestColumn` in `src/DbLive/Adapter` has the two names of the column and finds the scripts that can return one. `MsSqlDA.ExecuteUnlessTestAsync` and `PostgreSqlDA.ExecuteCommandAsync` read the result sets of such a script. `setup.test.sql` is not checked.
- **The error**: `DbLiveTestDeployedException`, an internal `DbLiveSqlException`, inside the exception of the deployment that names the file. It says how to name a test. The error that the script raised after the result set is its inner exception. `CodeItemDeployer` does not retry such a file.
- No public API and no new value in the `dblive` tables: `MinCompatibleVersion` stays.
- **Docs**: the rule is in §8.1 of `docs/llms-full.txt`, the error in §17; "A test under a wrong name" in `docs/unit-testing/index.md`, and links to it from the other pages.
- **Tests**: `TestUnderWrongNameTests` for each engine (every kind of script, with and without a transaction, a test of an error, scripts that are no tests, the setup file, the timeout and the errors), `SqlTestColumnTests`, `CodeItemDeployerTests`. With the check turned off 11 of the 21 tests of SQL Server fail, without the token the one of the timeout does (verified).

## See also
- `1001-one-file-name-format.md`: the wrong names that the name alone shows
