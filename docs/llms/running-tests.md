# DbLive: how SQL tests run

> One file of the DbLive reference for AI agents. Read https://zacoders.github.io/DbLive/llms.txt first: it has the hard rules ("rule 14") and says when to open which file.
> Sections by file, `https://zacoders.github.io/DbLive/llms/<file>`: `code.md` 6, 7, 18.6; `csharp-api.md` 11.1, 11.2, 11.3, 11.4, 11.5; `database.md` 15, 16; `deployment.md` 10, 12, 18.8; `docker-image.md` 19; `exceptions.md` 17.1; `files-and-settings.md` 4, 9; `migrations.md` 5, 8.6, 18.3, 18.4, 18.7, 18.9; `project.md` 2, 3, 14, 18.1, 18.2, 18.10, 18.11; `rename-column.md` 18.5; `running-tests.md` 8.2; `test-failures.md` 17.2; `test-frameworks.md` 11.6, 13, 18.12; `writing-tests.md` 8.1, 8.3, 8.4, 8.5.

### 8.2 Execution

For each test:
1. Open a transaction with `TestsTransactionIsolationLevel` (default `Serializable`) and timeout twice `UnitTestItemTimeout` (2 minutes): `setup.test.sql` and the test get `UnitTestItemTimeout` each.
2. Execute `setup.test.sql` of the folder, if any (SQL Server: `GO` allowed).
3. Execute the test script and collect all result sets (SQL Server: **no `GO`**, the whole file is one batch).
4. Check that the transaction of the test is still open, by its ID, after `setup.test.sql` and after the test script. If it is not, the test fails without evaluating the assertion (below). When one of the two raises an error, DbLive looks only for an end of the transaction that the error cannot have caused: `COMMIT` on SQL Server, `COMMIT` or `ROLLBACK` on PostgreSQL. It fails the test (below). Without one the test fails with the error, or passes when it is the one it expects (`expect`, 8.3).
5. Evaluate the assertion (8.3).
6. **Always roll back.** Tests leave no data behind and can be re-run, unless the test or the code it calls ended the transaction (below).

**A test must not end its transaction.** On SQL Server `ROLLBACK` without a savepoint name ends the transaction of the test, also inside a procedure the test calls: the usual error handler `begin catch if @@trancount > 0 rollback; throw; end catch` does it. That matters when the test catches the error, or when the procedure does not rethrow it: a test that expects the error with `expect` (8.3) passes after a rollback. `COMMIT` in the test or in `setup.test.sql` ends it too, on PostgreSQL as well (a procedure there cannot end the transaction of its caller, see below). DbLive compares the ID of the transaction before and after `setup.test.sql` and the test script (Section 10): the test fails with `The transaction of the test ended before the test did: ...` without evaluating the assertion. A test whose script fails with an error it does not expect fails with its error.

**What stays in the database when the transaction ended.** The other tests of the same test database see it. A database that is not dropped after the run keeps it for good, so run SQL tests only in a temporary one (below).
- What a `COMMIT` committed, on both servers.
- SQL Server: also what the test or the code it calls writes after the end of the transaction. It is committed at once, as in the application: DbLive runs a test without `IMPLICIT_TRANSACTIONS`, unlike `setup.test.sql` and the scripts of a deployment (Section 10). So the row that an error handler writes to a log after its `rollback` stays, also when the test expects the error and passes (verified). A test that reads such a table filters its own rows.
- Everything else is rolled back: on PostgreSQL what ran after the end, on SQL Server what `setup.test.sql` ran after it.

**A `COMMIT` before an error**, on PostgreSQL also a `ROLLBACK`, in the test or in `setup.test.sql`, fails the test too, whether it expects the error or not: `The transaction of the test ended before the test did: the test, its setup.test.sql or the code they call ran COMMIT, on PostgreSQL COMMIT or ROLLBACK, and then came the error below. ...`, then the error of the server.
- SQL Server: the `COMMIT` can be in a procedure that commits the transaction of its caller (`if @@trancount > 0 commit`, one `commit` too many); a balanced `begin transaction ... commit` is fine. An error can roll the transaction back itself, so another ID tells nothing after one. DbLive creates an empty temporary table, `#dblive_transaction`, in the transaction before every `setup.test.sql` and test script (about 0.6 ms each), which a rollback removes and a commit keeps (verified). A `ROLLBACK` before the error does not fail the test, and DbLive does not look for a transaction that the code began and committed after it.
- PostgreSQL: an error only aborts the transaction, and a procedure cannot end the one of its caller, so only the test or `setup.test.sql` can have ended it. DbLive sets the savepoint `dblive_test` before each of the two, and rolls back to it after an error: when the savepoint is gone, the test fails (verified on PostgreSQL 13 and 19). Under a savepoint `pg_export_snapshot()` fails with `25001`, and `xmin` of a row that the test wrote is not the ID that `pg_current_xact_id()` returns (verified).

**Msg 266 in a test (SQL Server).** SQL Server raises `Transaction count after EXECUTE indicates a mismatching number of BEGIN and COMMIT statements. ...` when a procedure returns with another `@@trancount` than it was called with. A procedure that rolls back and does not rethrow its error gets it only in a test, where the count goes from 1 to 0; the application calls it without a transaction. DbLive skips this one: `expect` is compared with the next error, and without a next error the test fails with `The transaction of the test ended before the test did: ...`. Every other Msg 266 is an error of the code, which the application gets too (below). Two limits (verified):
- A `try` around the call, in the test or in the code under test, catches Msg 266 too, and the code goes another way than in the application.
- Before the `expect` result set, in the Arrange part, Msg 266 fails the test when another error follows it.

In both cases let the procedure roll back to a savepoint of its own (next).

When a test does catch the error of a procedure, the procedure must not end a transaction it did not open. Inside a transaction of its caller it rolls back to a savepoint of its own (verified on SQL Server 2025):

```sql
create or alter proc dbo.AddOrder
    @Id int
as
begin
    declare @trancount int = @@trancount;
    begin try
        if @trancount = 0 begin transaction;
        else save transaction AddOrder;

        insert into dbo.Orders (Id) values (@Id);
        if @Id < 0 throw 50000, 'Id must be positive.', 1;

        if @trancount = 0 commit;
    end try
    begin catch
        -- a doomed transaction (xact_state() = -1) can only be rolled back as a whole
        if xact_state() = -1 or (xact_state() = 1 and @trancount = 0) rollback;
        else if xact_state() = 1 rollback transaction AddOrder;
        throw;
    end catch
end
```

**An error that dooms the transaction (SQL Server)**, any run-time error with `XACT_ABORT ON` or a failed conversion, cannot be rolled back to a savepoint, so a test cannot catch it: when the procedure rolls back the whole transaction, the test fails as above, otherwise with `The test, its setup.test.sql or the code they call caught an error after which SQL Server allows only a rollback of the whole transaction: ...`, then the error of the server (Msg 3998, `Uncommittable transaction is detected at the end of the batch. The transaction is rolled back.`). State such an error with `expect` (8.3), do not catch it (verified).

The same message comes when a procedure catches such an error and goes on in the transaction: it writes the error to a log table, runs DDL or `commit`, or rolls back to a savepoint. SQL Server then raises Msg 3930 or 3931, `The current transaction cannot be committed and ...`, with the same text for every error that the procedure caught. So DbLive does not take it for the error of the code: a test with `expect` fails too, and gets no line to paste (verified). Do not catch the error in the procedure: it reaches the caller, and the application writes the log.

On PostgreSQL a procedure called inside a transaction cannot end it: `ROLLBACK` or `COMMIT` in it fails with `2D000: invalid transaction termination`, and the test fails with that error (verified).

**A test must not leave a transaction open (SQL Server).** A `BEGIN TRANSACTION` without `COMMIT` in the test, in `setup.test.sql` or in a procedure they call (for example a procedure that returns between `begin transaction` and `commit` on one path) leaves `@@trancount` higher after the script than before it. DbLive compares the two for `setup.test.sql` and for the test script: the test fails with `The test left a transaction open: ...` without evaluating the assertion, and DbLive rolls back its transaction (verified). When a procedure called by the test script did it, SQL Server raises Msg 266, as in the application, and the message ends with it. So two procedures of which one begins a transaction and the other commits it fail the test with Msg 266, although nothing is left open at the end (verified). A balanced `begin transaction ... commit` in a test is fine: the `commit` only lowers `@@trancount`, and the transaction of the test is rolled back as usual. On PostgreSQL `BEGIN` inside the transaction of the test is only a warning.

**A test that runs as another user goes back to its own (SQL Server).** A test or `setup.test.sql` that runs `execute as user = '...'` (or `login`) without `revert` and ends without an error fails: `The script did not go back to its user: it ran EXECUTE AS without REVERT. ...`, for the setup file after `Setup file error (<path>): `. SQL Server raises no error itself, but kills the session when the next test gets it from the connection pool; DbLive 2.0.0 failed the test or the next one with `Cannot continue the execution because the session is in the kill state.`
- Use `exec ('...') as user = '...'` for the act. It goes back by itself, also after an error, so it is the form for a test with `expect`: `select 'error' as expect, '...' as message; exec ('exec dbo.AddOrder @Id = -1') as user = 'TestApplication';`. An error that ends the batch (`throw`) skips a `revert` after it, and a `revert` in a `catch` fails after an error that dooms the transaction (all verified).
- A test that ends with an error, an expected one too, does not fail for the user: DbLive goes back itself, and the next test runs.
- A `rollback` removes a user that the test created. SQL Server then fails the next `select` of a test that still runs as that user: `The server principal "S-1-9-3-..." is not able to access the database ...` (Msg 916, verified). The next test runs.
- `revert` works only in the database where `execute as` ran, and not after `with no revert`. After `with cookie into @c` it is `revert with cookie = @c`. Nested `execute as` needs one `revert` each. An `execute as` inside a procedure ends with the procedure.

`setup.test.sql` and the test run one after the other in the same transaction. Data changes made by `setup.test.sql` are visible to the test. Session state (temporary tables, variables, `SET` options) depends on the provider: on SQL Server the test runs on a reset session and does not see it, and DbLive sets the level of the test transaction (`TestsTransactionIsolationLevel`) before the test, so a `set transaction isolation level` of `setup.test.sql` does not reach it either (verified); on PostgreSQL a transaction is one session, and the test sees the temporary tables and settings of `setup.test.sql` (verified; Section 10). Use permanent tables in `setup.test.sql`: they work the same on both providers. If the setup file fails, the test file does not run, and the test fails with an `ErrorMessage` that names the setup file: `Setup file error (Tests/Orders/setup.test.sql): <error>`. A test or setup file that runs longer than `UnitTestItemTimeout` fails with `ExecutionTimeoutException` (Section 10), on both providers: `ErrorMessage` is `Execution Timeout Expired. The script ran longer than its timeout of 00:01:00.`, for the setup file after `Setup file error (<path>): `. Each file has its own limit, so the two together may run up to twice `UnitTestItemTimeout`. When both run almost to their limits, the transaction of the test can run out first: `Execution Timeout Expired. The transaction of the test ran longer than its timeout of 00:02:00 (twice UnitTestItemTimeout).`

`DeployAsync` does not run the tests. They run in a test project, against a new database: in xUnit `[SqlFact]` runs them one by one (`RunTestAsync`) and `[SqlDeployFact]` all of them after the release and after the breaking phase (Section 13); another test framework does the same with the types of `DbLive.Testing` (below). `IDbLiveTester.RunAllTestsAsync()` runs all of them against a deployed database, one at a time by default (`NumberOfThreadsForTestsRun`, below). The deployment test calls it. Call it yourself only to run the tests with code of your own, without a test framework. It does not deploy.

**Run SQL tests only in a temporary database** (rule 12): create it, deploy to it, run the tests, drop it. Not in a database that stays, such as a local, a QA or a production one. A test is rolled back, but what the code commits stays there for good (above): on SQL Server an error handler that rolls back and then writes a row to a log table, as in older code, adds a row in every run, also when the test passes. In production the tests also take locks on the tables that the applications use, at `Serializable`, the default. `DbLiveTestDatabase` (Section 11.6) does all four steps with any fixture builder of Section 11.5:

```csharp
using DbLive;
using DbLive.MSSQL;
using DbLive.Testing;
using System.Reflection;

IDbLiveFixtureBuilder fixtureBuilder = new LoggingFixtureBuilder(new MsSqlContainerFixtureBuilder(typeof(MyDbMarker).Assembly));

await using DbLiveTestDatabase database = await DbLiveTestDatabase.DeployAsync(fixtureBuilder, dropDatabaseOnDispose: true);
await database.Tester.RunAllTestsAsync();

// the ready-made fixture builders log nothing: without a log UnitTestsFailedException names the failed tests, but not why they failed
public class LoggingFixtureBuilder(IDbLiveFixtureBuilder fixtureBuilder) : IDbLiveFixtureBuilder
{
    public async Task<DbLiveBuilder> GetBuilderAsync() => (await fixtureBuilder.GetBuilderAsync()).LogToConsole();

    public Assembly GetProjectAssembly() => fixtureBuilder.GetProjectAssembly();
}
```

`DbLiveBuilder.CreateTester()` gives a tester for the database of the connection string, whichever it is, and creates and drops none. With it, create a new database (`CreateDbIfNotExists`) and drop it after the tests yourself: the builder has no method for the drop.

On SQL Server, C# tests in the same process that connect with the same connection string can get a connection of DbLive from the pool at the level of the last SQL test (`Serializable` by default): give DbLive another `Application Name` (Section 11.1, `SetDbConnection`).

SQL tests in another test framework than xUnit v3 (NUnit, MSTest, TUnit, xUnit v2). **For MSTest take the ready recipe of Section 18.12.** The types of `DbLive.Testing` (Section 11.6) do what `DbLive.xunit.v3` does, without a test framework, and take the fixture builders of Section 11.5. `DbLive.xunit.v3` is built on them:

```csharp
using DbLive.MSSQL;
using DbLive.Testing;

IDbLiveFixtureBuilder fixtureBuilder = new MsSqlContainerFixtureBuilder(typeof(MyDbMarker).Assembly);
// on a server of your own: new MsSqlFixtureBuilder(typeof(MyDbMarker).Assembly, "Server=localhost;Database=master;Trusted_Connection=True;TrustServerCertificate=True;")

// The deployment test, in one test: a new database, three deployments as in production, all SQL tests after the release
// and after the breaking phase, the schema check (Section 13.3). Drops the database at the end.
await DbLiveDeploymentTest.RunAsync(fixtureBuilder, Console.WriteLine, dropDatabaseOnComplete: true);

// Every SQL test as a test case of its own.
// The test cases, in a data source of the framework: read from the dll of the SQL project, without a database.
IReadOnlyList<SqlTestInfo> testCases = DbLiveSqlTests.Get(typeof(MyDbMarker).Assembly);

// The setup of the test class: a new database, deployed once (migrations, code, breaking; no SQL tests).
DbLiveTestDatabase database = await DbLiveTestDatabase.DeployAsync(fixtureBuilder, dropDatabaseOnDispose: true);

// A test case: one SQL test by its relative path; assert result.IsSuccess with result.ErrorMessage.
TestRunResult result = await database.Tester.RunTestAsync(Console.WriteLine, testCase.RelativePath);

// The cleanup of the test class: drops the database.
await database.DisposeAsync();
```

- `Console.WriteLine` stands for the output of the test, for example `TestContext.WriteLine` in MSTest and NUnit. The deployment test writes the log of DbLive there; a builder of your own logs there with `LogTo(writeLine)` (Section 11.1).
- The test database belongs to a test class: create it in the setup of the class (`[ClassInitialize]` in MSTest, `[OneTimeSetUp]` in NUnit) and dispose it in its cleanup. Test classes that the framework runs in parallel each get a database of their own; the SQL tests of a class share it, each in its rolled-back transaction.
- Name the test case by `RelativePath`; `SqlTestInfo.ToString()` returns it. `SourceFilePath` is the `.sql` file in the source project, for a framework that shows the source of a test.
- Do not catch the exception of `DbLiveSqlTests.Get`: an error of the project (`ScriptsNotEmbeddedException`, an invalid `settings.json`, a file outside the project folders) must fail the discovery, not end as a run without SQL tests.
- With `MsSqlFixtureBuilder` and `PostgreSqlFixtureBuilder` a test process stopped before the drop leaves its database on the server (Section 11.5). The container builders leave none.

**C# tests on the test database.** A SQL test is one session in one transaction. Write a C# test for what it cannot check: (1) the data access code of the application against the deployed procedures (parameter names, column names and types as C# reads them); (2) two sessions at once (two workers on one queue, two inserts of the same key). Connect with `fixture.ConnectionString` of `DbLiveTestFixture` (Section 13.2), or `database.ConnectionString` of `DbLiveTestDatabase` (Section 11.6). Put these tests in a test class of their own with the same fixture type (`MyDbTestFixture` of Section 13.2 below): every class gets a new database. Do not write a fixture builder only to get the connection string.

```sql
-- Code/dbo.TakeJob.sql
create or alter proc dbo.TakeJob
as
    set nocount on;

    update top (1) dbo.Job with (rowlock, updlock, readpast)
    set TakenUtc = sysutcdatetime()
    output inserted.JobId
    where TakenUtc is null;
```

```csharp
using Microsoft.Data.SqlClient;
using System.Data;
using Xunit;

public class JobQueueTests(MyDbTestFixture fixture) : IClassFixture<MyDbTestFixture>
{
    [Fact]
    public async Task Two_workers_take_different_jobs()
    {
        CancellationToken cancellation = TestContext.Current.CancellationToken;

        await using SqlConnection worker1 = new(fixture.ConnectionString);
        await using SqlConnection worker2 = new(fixture.ConnectionString);
        await worker1.OpenAsync(cancellation);
        await worker2.OpenAsync(cancellation);

        await using SqlCommand addJobs = new("insert into dbo.Job (Name) values ('first'), ('second');", worker1);
        await addJobs.ExecuteNonQueryAsync(cancellation);

        // The first worker still works on its job: its transaction stays open until the end of the test.
        await using SqlTransaction transaction = worker1.BeginTransaction();
        await using SqlCommand take1 = new("dbo.TakeJob", worker1, transaction) { CommandType = CommandType.StoredProcedure };
        await using SqlCommand take2 = new("dbo.TakeJob", worker2) { CommandType = CommandType.StoredProcedure };

        int job1 = Assert.IsType<int>(await take1.ExecuteScalarAsync(cancellation));
        int job2 = Assert.IsType<int>(await take2.ExecuteScalarAsync(cancellation));

        Assert.NotEqual(job1, job2);
    }
}
```

The example is verified, also on PostgreSQL (`for update skip locked`). Without `readpast` the second call waits and fails with the command timeout (30 seconds by default).

- Nothing rolls a C# test back. What it commits stays in the database of its test class: the other tests of the class see it, and the SQL tests too when `[SqlFact]` is in the same class. Let each test of the class use rows of its own.
- SQL Server: the C# tests share the connection pool with the deployment, and SQL Server keeps the isolation level of a pooled connection. A connection from the pool is at the `TransactionIsolationLevel` of the project (or at a level that a script set), a new connection at `READ COMMITTED`, so two sessions of one test can be at different levels (verified). With the default `ReadCommitted` nothing is to do. With another level, or with SQL tests in the same class (`Serializable` by default), connect with a pool of their own: `new SqlConnectionStringBuilder(fixture.ConnectionString) { ApplicationName = "MyApp" }.ConnectionString` (verified: `READ COMMITTED`). Without it the procedure above fails at `Serializable` with Msg 650 "You can only specify the READPAST lock in the READ COMMITTED or REPEATABLE READ isolation levels." (verified). `SqlConnection.BeginTransaction()` without a level sets `READ COMMITTED`, whatever the connection had.
- PostgreSQL: use the connection string as it is. Npgsql resets a pooled connection, and DbLive has reloaded the types of the database (enums, domains) for this string (Section 11.1).

`RunAllTestsAsync` does not deploy. Before the first test it checks the database, and runs no test if a check fails:
- the caller has no transaction: inside a `TransactionScope` it fails with `NotSupportedException`, before it connects (Section 10);
- the connection string, before it connects: `Pooling=False` and `MultipleActiveResultSets=True` on SQL Server and `Enlist=False` fail with `NotSupportedException` (Section 11.1, `SetDbConnection`);
- the database exists, otherwise `DatabaseNotFoundException` (Section 17);
- the DbLive tables exist, otherwise `DatabaseNotDeployedException` (namespace `DbLive.Testing`): the project was never deployed there, or the connection string points to another database;
- the database does not require a newer DbLive, otherwise `DatabaseRequiresNewerDbLiveException` (Section 15); the check only reads, a deployment stores the requirement;
- the ProjectId, compare only (Section 14): with a `ProjectId` in `settings.json`, a database with another value or with none fails with `ProjectIdMismatchException`;
- `TestsTransactionIsolationLevel` and `TransactionIsolationLevel` are supported by the provider, as at the start of a deployment.

Each result goes to the log by the relative path of the test file: `PASSED: Tests/Orders/select-order.test.sql`, or `FAILED: <path>. Error Message: <why>` with the exception of the test; nothing is written to the `dblive` tables. If any test fails, `RunAllTestsAsync` throws `DbLive.Testing.UnitTestsFailedException` after all tests have run: `Unit test run failed. Failed test count X of Y: '<path>', '<path>'.`, with the first ten failed tests by relative path, sorted, then "and N more". Its properties: `FailedCount`, `TotalCount`, and `FailedTests` (relative paths of the failed test files, sorted). Unhandled, it fails the calling test and gives a console app a non-zero exit code.

**One at a time by default.** `RunAllTestsAsync` runs the tests one after another, the files of `Tests` and then the test files of `Code`, each by relative path. `[SqlFact]` runs them one after another too, in the order that xUnit decides (Section 13.2). No test runs next to another one. A small test takes milliseconds: 300 tests that insert a row and read it took less than 2 seconds (measured on SQL Server 2025).

**In parallel.** For many or long tests set `"NumberOfThreadsForTestsRun"` in `settings.json` to more than 1. Tests that write and read the same tables then deadlock, and SQL Server looks for deadlocks every 5 seconds, more often after it found one: the 300 tests above took less than 1 second on 10 threads, but 40 tests that write to one table without an index took 4 to 12 seconds instead of 0.2. So measure both. With more than one thread `RunAllTestsAsync` runs the tests in three steps:
1. In parallel: the tests that change no database objects. `Serializable` keeps their data apart.
2. One at a time: the tests that change database objects, that is, whose text or whose `setup.test.sql` has `create`, `alter`, `drop`, `truncate`, `disable trigger`, `enable trigger`, `sp_rename` or `sp_refreshsqlmodule`, also in a string (`exec('create or alter ...')`), not in a comment and not for a temporary table (`#t`, `create temp table`). A comment with `'`, `"`, `]` or `$` in it counts (`-- the customer's order: create it`): it could be a part of a string, and a word too many only makes the test run alone. An isolation level protects data, not the definitions of objects: on SQL Server a test next to them could run the procedure they replaced (Section 8.5). A change that the text does not show, made by a procedure that the test calls, is not recognized: keep one thread then.
3. One at a time: the tests that failed in step 1, once more, whatever the error. Tests that run in parallel can fail only because of each other, with a deadlock (Msg 1205 on SQL Server, `40P01` on PostgreSQL), so the second result is the result of the test (verified on both providers). A test that ran alone does not run again.

The first failure of a test that runs again is a warning in the log, with its error: `FAILED in parallel with other tests, will run again alone: <path>. Error Message: <why>`. The second run logs `PASSED: <path>` or `FAILED: <path>. ...`. After the summary comes `Tests that failed in parallel with other tests and passed alone: N.` when there are any. Read these warnings: a deadlock between two tests can also be one that the application has. When a test fails twice with different errors, look at both: a test that commits rows fails first with `The transaction of the test ended before the test did: ...` and then, for example, with a duplicate key.
