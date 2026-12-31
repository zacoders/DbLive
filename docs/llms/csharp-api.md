# DbLive: C# API

> One file of the DbLive reference for AI agents. Read https://zacoders.github.io/DbLive/llms.txt first: it has the hard rules ("rule 14") and says when to open which file.
> Sections by file, `https://zacoders.github.io/DbLive/llms/<file>`: `code.md` 6, 7, 18.6; `csharp-api.md` 11.1, 11.2, 11.3, 11.4, 11.5; `database.md` 15, 16; `deployment.md` 10, 12, 18.8; `docker-image.md` 19; `exceptions.md` 17.1; `files-and-settings.md` 4, 9; `migrations.md` 5, 8.6, 18.3, 18.4, 18.7, 18.9; `project.md` 2, 3, 14, 18.1, 18.2, 18.10, 18.11; `rename-column.md` 18.5; `running-tests.md` 8.2; `test-failures.md` 17.2; `test-frameworks.md` 11.6, 13, 18.12; `writing-tests.md` 8.1, 8.3, 8.4, 8.5.

## 11. C# API

Namespaces: what a deployer calls is in `DbLive`: the builder and its methods, `IDbLive`, `DeployParameters`, `IDbLiveFixtureBuilder`, and DbLive's exceptions of Section 17 but three. The tests are in `DbLive.Testing` (`IDbLiveTester`, `TestRunResult`, `UnitTestsFailedException`, `DatabaseNotDeployedException`, `SchemaChangedException` of the deployment test, and the SQL tests in any test framework: `DbLiveTestDatabase`, `DbLiveSqlTests`, `SqlTestInfo`, `DbLiveDeploymentTest`), the providers in `DbLive.MSSQL` and `DbLive.PostgreSQL`, the xUnit integration in `DbLive.xunit` (the package is `DbLive.xunit.v3`). Every other type is internal (see [Versioning](https://zacoders.github.io/DbLive/versioning/)).

### 11.1 `DbLiveBuilder` (namespace `DbLive`)

```csharp
public sealed class DbLiveBuilder : IDisposable, IAsyncDisposable
{
    public IDbLive CreateDeployer();
    public IDbLiveTester CreateTester();    // DbLive.Testing: run all SQL tests, or one by relative path. Only in a temporary database (Section 8.2)
}
```

Extension methods:

| Method | Package / namespace | Purpose |
|---|---|---|
| `.SqlServer()` | `DbLive.MSSQL` | Use the SQL Server provider. |
| `.PostgreSQL()` | `DbLive.PostgreSQL` | Use the PostgreSQL provider. |
| `.SetDbConnection(string sqlDbConnectionString)` | `DbLive` | Target database. The database name in it is created when `CreateDbIfNotExists` is true. Connection pooling and enlistment stay on, as by default: DbLive runs its transactions with `TransactionScope`, and on SQL Server it opens several connections in one transaction, which get the session of the transaction only from the connection pool. `Pooling=False` on SQL Server and `Enlist=False` on either provider fail `DeployAsync` and `RunAllTestsAsync` at their start with `NotSupportedException`, before they connect (Section 17); without the check the first deployment failed in the self-deployment with "Implicit distributed transactions have not been enabled" (`Pooling=False`) or with "The script ended the transaction that DbLive runs it in" (`Enlist=False`), both verified. `MultipleActiveResultSets=True` (MARS) on SQL Server fails them the same way: under MARS a transaction begun with T-SQL (`BEGIN TRANSACTION`, or implicit) ends with its batch, SQL Server rolls it back with Msg 3997 "A transaction that was started in a MARS batch is still active at the end of the batch", and a code file runs its `GO` batches in one such transaction (Section 6). Without the check every code file failed, after the migrations of the deployment were committed (verified). DbLive does not use MARS: an application that needs it keeps it in its own connection string and gives DbLive one without it. On PostgreSQL DbLive keeps one connection open for a transaction (the deployment, a migration, a SQL test) and closes it when the transaction has ended. So PostgreSQL works with `Pooling=false`, and with `Maximum Pool Size=1`: the connection of the deployment lock (Section 12.1) is not from the pool (both verified). DbLive passes the connection string to the provider as it is, so its connections share the connection pool with every connection of the process that has the same connection string, and `NpgsqlConnection.ClearPool` or `SqlConnection.ClearPool` with that string reaches them. A process that drops the database with its own SQL (`drop database ... with (force)`) and deploys it again clears the pool in between: `NpgsqlConnection.ClearPool(new NpgsqlConnection(connectionString));`. Without it the next deployment gets a session that the drop ended: `57P01: terminating connection due to administrator command` (verified). SQL Server keeps the transaction isolation level of a pooled connection: a connection goes back to the pool at the level of DbLive's last transaction or script on it (`Serializable` after the SQL tests by default), and the next connection of the application with the same connection string can get it, so that its statements outside a transaction and its T-SQL transactions (`begin transaction`) run at `Serializable`; `SqlConnection.BeginTransaction()` without a level sets `READ COMMITTED` itself (verified with SqlClient 6.1.8). DbLive is meant to run in a process of its own (a deployer, a test project). When it runs in the process of an application with the same connection string (a deployment at the startup of the application, SQL tests next to C# tests that connect with it), give DbLive another `Application Name` (`...;Application Name=MyApp.DbLive`): another connection pool (verified). PostgreSQL resets the session when the connection goes back to the pool (Npgsql runs `discard all`), unless the connection string sets `No Reset On Close=true`: then a `SET` without `LOCAL` (`search_path`, `role`; verified for a migration) and a temporary table of a script, and the isolation level that DbLive sets on the session for a script without a transaction (Section 9.3) stay on the pooled connection, for the scripts after it and for the connections of the application with the same connection string. Leave it out of the connection string of DbLive. Npgsql loads the types of the database (enums, domains) once for a connection string, when the first connection of the process with it opens, and cannot read a type created after that; a deployment opens its first connection before its migrations. After a deployment that succeeded DbLive reloads the types (`NpgsqlConnection.ReloadTypesAsync`) for the connection string that you gave it: the SQL tests in the process of the deployment and every connection of the process with the same connection string, also a pooled one, read the enums and domains that the deployment created (verified). When the reload fails (a broken connection), `DeployAsync` fails with the error of Npgsql although the deployment is committed, and the log says so: running the deployment again is safe, it deploys nothing and reloads the types. DbLive does not turn the error into a warning: the connections of the process would fail later on the new types, far from the cause. An `NpgsqlDataSource` of the application keeps types of its own: one that opened a connection before the deployment fails on such a value with `InvalidCastException: Reading as 'System.Object' is not supported for fields having DataTypeName '-.-'` until its `ReloadTypesAsync()`; one that opens its first connection after the deployment reads it (verified). SqlClient keeps no types of the database. |
| `.SetProject(Assembly)` | `DbLive` | Read the scripts embedded in the SQL project assembly (Sections 3.1, 3.4). |
| `.SetScriptsFolder(string scriptsPath)` | `DbLive` | Read the scripts from a folder instead (Section 3.4). |
| `.LogToConsole()` | `DbLive` | Serilog console logger, Information and above. |
| `.LogToConsole(LogLevel minimumLevel)` | `DbLive` | The same with another minimum level (`Microsoft.Extensions.Logging.LogLevel`): `Warning` for a quiet log, `Debug` for the error of every failed attempt of a code file that is retried in the next round (Section 6), `None` for no log. |
| `.LogTo(ILoggerFactory)` | `DbLive` | The logging of the application (`Microsoft.Extensions.Logging`), for DbLive inside an application with a host: `LogTo(host.Services.GetRequiredService<ILoggerFactory>())`. The log level filters of the application decide what is logged; there is no minimum level here. The category is the full name of the class that logs (`DbLive.Deployers.Code.CodeDeployer`), and every category starts with `DbLive`, so `"Logging": { "LogLevel": { "DbLive": "Warning" } }` applies to the whole log. The values of a message are passed as properties with its template. The builder does not dispose the factory. |
| `.LogTo(Serilog.ILogger)` | `DbLive` | Any Serilog logger. The builder does not dispose it. |
| `.LogTo(Action<string> writeLine, LogLevel minimumLevel = LogLevel.Information)` | `DbLive` | One line per event to a delegate, `[12:34:56 INF] message` with the exception on the next lines: the output of a test in any test framework (`LogTo(TestContext.WriteLine)`). Logs `minimumLevel` and above, as `LogToConsole(LogLevel)`. The delegate gets one line at a time, also while the SQL tests run in parallel. |
| `.LogToXUnitOutput(ITestOutputHelper)` | `DbLive.xunit.v3` | Log to the output of an xUnit test (`Xunit.ITestOutputHelper`): `LogTo(output.WriteLine)`, Information and above. With another level: `LogTo(output.WriteLine, LogLevel.Debug)`. |

Exactly one provider, one connection and one project (`SetProject` or `SetScriptsFolder`) are required; when one of them is set twice, the last call wins. DbLive reads the scripts only from the SQL project assembly or a folder. Calling a configuration method after `Create*` creates the objects anew on the next `Create*` call. The builder has no other configuration: the dependency injection inside it is internal.

Connection string helpers (handy for tests):

```csharp
using DbLive.MSSQL;       // "…".SetMsSqlDatabaseName("X"), "…".SetRandomMsSqlDatabaseName() -> "DbLive--<guid>"
using DbLive.PostgreSQL;  // "…".SetPostgreSqlDatabaseName("x"), "…".SetRandomPostgreSqlDatabaseName() -> "dblive--<guid>"
```

### 11.2 `IDbLive`

```csharp
Task DeployAsync(DeployParameters parameters);
```

Deploys only. The SQL tests are not part of it (Section 8.2). Call it outside any `TransactionScope`: inside one it fails with `NotSupportedException` (Section 10).

A SQL error of a script is a `DbLiveSqlException` (`SqlError` holds the details of the server, below), the inner exception of the deployment errors of Section 17. `SqlError` is empty for a timeout, and on PostgreSQL for a lost connection: the message has the cause then. On SQL Server a lost connection or a killed session is a `SqlException` like any other error, and `SqlError` holds its errors as SqlClient gives them (a transport-level error, the error of a killed session). A script that runs longer than its timeout throws `ExecutionTimeoutException`, a `DbLiveSqlException` with the same message on both providers (Section 10). For a lost connection on PostgreSQL the message is the distinct messages of the provider's exception chain, one per line, because Npgsql wraps the cause in `NpgsqlException` "Exception while reading from stream". The provider's exception is the inner exception.

`SqlError` holds the error of the server, without stack traces. SQL Server: `SQL Server error:`, then `The batch starts at line <N> of the file.`, then for each error `Msg <number>, Level <level>, State <state>, Line <line>`, the message, and `Procedure: <name>` when the error is in a procedure, view, function or trigger. The errors are as SQL Server gives them, and SQL Server counts `Line` from the start of the `GO` batch: an error in the batch itself is on line `<N> + Line - 1` of the file. An error inside a procedure, function or trigger that the batch calls counts from the start of that object (`Procedure` names it), and an error inside dynamic SQL (`exec('...')`) from the start of that text; a compile error of the `create procedure` of the batch itself has `Procedure` set and counts from the start of the batch. The batch line is there in a file of one batch too (`line 1`). DbLive does not read the count of `GO <count>`: each repetition counts as a batch of its own, so the batches after it get lines further down the file than they are. An error that is not in a batch of the file (the connection, the isolation level, `begin`/`commit` of the transaction of a code file) and the error of a SQL test (one command, no `GO`) have no batch line. SqlClient adds the informational messages of the failed batch (`PRINT`, `RAISERROR` with severity 10 or less) after the errors, in `SqlError` and in the message: `Msg 0, Level 0, State 1, Line 1` and the text for each `PRINT`, so a script that prints its progress and fails has its printed lines there (verified with `print 'progress 1'; print 'progress 2'; select 1/0;` on SQL Server 2025). DbLive shows the output of `PRINT` nowhere else. PostgreSQL: `PostgreSQL error:`, then `Severity`, `SqlState`, `Message`, `Hint` (`42883` up to PostgreSQL 18: `No function matches the given name and argument types. You might need to add explicit type casts.`; PostgreSQL 19 gives the reason, such as `No function of that name accepts the given number of arguments.`, as the detail, and the hint `You might need to add explicit type casts.` only when a cast can help), `InternalQuery`, `Where`, `Routine`. Npgsql writes `POSITION: <n>` and `DETAIL: <detail>` of the server into `Message`, on lines of their own. Npgsql redacts the detail unless the connection string has `Include Error Detail=true`: `DETAIL: Detail redacted as it may contain sensitive data. Specify 'Include Error Detail' in the connection string to include this information.` DbLive does not change the connection string, so for the detail in the errors of a deployment add the option to it. `PostgreSqlFixtureBuilder` and `PostgreSqlContainerFixtureBuilder` add it to the connection string of the test database, unless the string that you gave them sets it; a fixture builder of your own adds it itself. The detail often says what to fix: the objects that depend on a dropped table (`view v1 depends on table t1`), the key of a duplicate row (`Key (id)=(1) already exists.`). It can have values of rows: of a row that violates a `CHECK` or `NOT NULL` constraint all its values, each cut to 64 characters. To keep them out of the exception and the log, leave the option out. The message of a failed SQL test has the same lines, and the hint of the server on a last line, `HINT: <hint>`. `POSITION` counts characters from the start of the failed statement, not of the file: Npgsql splits the file into statements, at each `;` outside quotes, comments and parentheses, and sends them as separate statements. A `;` inside a `begin atomic` body cuts that body too: for `42601` in a script that has the words `begin atomic`, the message and `SqlError` end with a line of DbLive about it (Section 6).

The deployment errors that name the failed file (`MigrationDeploymentException`, `CodeDeploymentException`, `FolderDeploymentException`) hold it in their message, after the line that names the file; an error without the details of the server holds the message of the `DbLiveSqlException` there. So the log has it too. DbLive writes no failure to the `dblive` tables (Section 15): the exception and the log are where an error is.

DbLive's database access is internal: `DeployAsync` creates the database (`CreateDbIfNotExists`) and checks it, the test databases and deployment tests of Section 11.6 (and the xUnit fixtures built on them) drop theirs. Other SQL runs on a connection of your own (ADO.NET, Dapper) with the same connection string; in a test it is `ConnectionString` of the fixture or of `DbLiveTestDatabase` (Section 8.2, "C# tests on the test database"). A provider written outside the DbLive repository is not supported.

### 11.3 `DeployParameters` (record, namespace `DbLive`)

| Property | `new()` default | Meaning |
|---|---|---|
| `CreateDbIfNotExists` | `false` | Create the database if missing (SQL Server connects to `master`, PostgreSQL to `postgres`; needs permission). An existing database needs neither: DbLive connects to the database first, and to `master` or `postgres` only when that fails with error 4060 (SQL Server) or `3D000` (PostgreSQL). So a login with access to its own database only can deploy with it on: a contained user, the usual one on Azure SQL, or a PostgreSQL role without `CONNECT` on `postgres`. Off, a missing database fails the deployment with `DatabaseNotFoundException` before anything runs (Section 17). Two deployments that create the database at the same time: one creates it, the other goes on to the deployment lock (Section 12.1). Only for local and test databases (rule 18). |
| `DeployMigrations` | `true` | Apply pending migrations. |
| `DeployCode` | `true` | Deploy changed code files. |
| `DeployBreaking` | `false` | Run the breaking phase (Section 5.5): the guard, the breaking scripts of the Code folder, the pending breaking scripts of migrations. |
| `RepairMigrationChecksums` | `false` | Accept edited applied migrations by updating stored hashes. |

Presets (each access returns a new instance; adjust with `with { ... }`):

| Preset | CreateDb | Migrations | Code | Breaking |
|---|---|---|---|---|
| `DeployParameters.Default` | no | yes | yes | no |
| `DeployParameters.Breaking` | no | no | no | yes |

Even with all flags off, a deployment still performs: ProjectId validation, self-deployment, settings validation, the applied versions check (Section 5.2), checksum validation, saving migration items, BeforeDeploy and AfterDeploy. There is no flag for the SQL tests: a deployment never runs them (Section 8.2).

### 11.4 `IDbLiveTester` (namespace `DbLive.Testing`)

```csharp
Task RunAllTestsAsync();   // all SQL tests, one at a time by default (NumberOfThreadsForTestsRun), each result logged; throws UnitTestsFailedException (Section 8.2)
Task<TestRunResult> RunTestAsync(Action<string> writeLine, string relativePath);   // one test: a test case of [SqlFact] or of Section 11.6; also a test of a migration (Section 8.6)
// TestRunResult (DbLive.Testing): IsSuccess, ErrorMessage, Exception; the output of the test goes to writeLine
```

Run the tests only in a temporary database (rule 12, Section 8.2). The tester of `DbLiveBuilder.CreateTester()` runs them in the database of the connection string, whichever it is, and creates and drops none. The `Tester` of a `DbLiveTestDatabase` (Section 11.6) has a new database, which is dropped at the end: prefer it.

`RunAllTestsAsync` checks the connection string and the database first (DbLive tables, the minimum DbLive version, ProjectId, isolation levels; Section 8.2). `RunTestAsync` does not check the database and does not store the result: the test database (`DbLiveTestDatabase`, or the `[SqlFact]` fixture built on it) has just deployed the database. Both fail with `NotSupportedException` inside a `TransactionScope` of the calling code (Section 10).

`RunTestAsync` finds the test by its relative path ignoring case, with `\` taken as `/`: `tests\orders\select-order.test.sql` runs `Tests/Orders/select-order.test.sql`. A path that is not a test of the project throws `KeyNotFoundException`, which names the path (Section 17).

A test of a migration (`Migrations/007.phones-moved.test.sql`, Section 8.6) runs only with the tester of a `DbLiveTestDatabase` (`DbLiveTestFixture.Tester`), in one more new database of its fixture builder. A step that fails is a failed `TestRunResult`. `InvalidOperationException`: the fixture builder gave no new database, so the test did not run, and no database was dropped. The tester of `DbLiveBuilder.CreateTester()` throws `NotSupportedException` for it. `RunAllTestsAsync` runs none of them and logs how many there are.

### 11.5 `IDbLiveFixtureBuilder` (namespace `DbLive`) and the fixture builders

```csharp
public interface IDbLiveFixtureBuilder
{
    Task<DbLiveBuilder> GetBuilderAsync();   // once per fixture and once per migration test: provider, connection string of a new database, project
    Assembly GetProjectAssembly();           // the SQL project assembly; [SqlFact] discovery reads the tests from it
}
```

The caller owns the builder it gets and disposes it at the end, after the drop of the database: `DbLiveTestDatabase` in its `DisposeAsync` (and `DbLiveTestFixture`, built on it), `DbLiveDeploymentTest.RunAsync` at its end (and `DeploymentTest.DeployAsync`, built on it). `GetBuilderAsync` returns a new builder with another database name on every call, never a shared one. A test of a migration (Section 8.6) calls it once more, also while the fixture uses its own database; a builder that gives the same database again fails that test with `InvalidOperationException`, and the database is not touched.

Ready-made implementations; each takes the SQL project assembly and gives every `GetBuilderAsync` call a new random database name (`DbLive--<guid>` on SQL Server, `dblive--<guid>` on PostgreSQL). They do not create the database: the fixture's deployment does (`CreateDbIfNotExists = true`), and a test of a migration creates its own.

| Class | Package / namespace | Database |
|---|---|---|
| `MsSqlFixtureBuilder(Assembly project, string connectionString)` | `DbLive.MSSQL` / `DbLive.MSSQL` | On the server of `connectionString`; its database name is replaced. |
| `PostgreSqlFixtureBuilder(Assembly project, string connectionString)` | `DbLive.PostgreSQL` / `DbLive.PostgreSQL` | Same, PostgreSQL. Adds `Include Error Detail=true`, unless `connectionString` sets it (Section 11.2); so does `PostgreSqlContainerFixtureBuilder`. |
| `MsSqlContainerFixtureBuilder(Assembly project)`, `MsSqlContainerFixtureBuilder(Assembly project, string image)` | `DbLive.Testcontainers.MSSQL` / `DbLive.MSSQL` | SQL Server in Docker; without `image`: `mcr.microsoft.com/mssql/server:2025-latest`, SQL Server 2025 with its updates. |
| `PostgreSqlContainerFixtureBuilder(Assembly project)`, `PostgreSqlContainerFixtureBuilder(Assembly project, string image)` | `DbLive.Testcontainers.PostgreSQL` / `DbLive.PostgreSQL` | PostgreSQL in Docker; without `image`: `postgres:19`, a major version, with its minor releases. |

With `MsSqlFixtureBuilder` and `PostgreSqlFixtureBuilder` a test process that stops before the end of the test database or of the deployment test, which drop the database there (Sections 11.6, 13), leaves its database on the server: a test host stopped in the debugger, by Ctrl+C or by a crash. Nothing removes it later. Find such databases when no test runs, `select name from sys.databases where name like 'DbLive--%';` (PostgreSQL: `select datname from pg_database where datname like 'dblive--%';`), and drop them. The container builders leave none: the container goes away (below).

The default image is not a public constant. A new major version of the database engine in it is a breaking change and comes only in a major DbLive release; an update within the same major version is not ([Versioning](https://zacoders.github.io/DbLive/versioning/)). Pass the image to stay on one version.

Container builders: one container per image per test process, started by the first `GetBuilderAsync` call; concurrent calls wait for that start and share the container. `dotnet test` runs each test project in a process of its own, so two test projects start two containers. A failed start is not retried: every fixture of the process fails with its exception (Docker not running, image not found). The container is not stopped by DbLive; the Testcontainers resource reaper (Ryuk) removes it when the test process ends. With `TESTCONTAINERS_RYUK_DISABLED=true`, which some CI runners set, nothing removes it: it runs until the runner or a script removes it.
