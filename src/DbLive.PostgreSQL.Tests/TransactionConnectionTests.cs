using DbLive.Adapter;
using Npgsql;
using System.Transactions;

namespace DbLive.PostgreSQL.Tests;

/// <summary>
/// The calls of the data access in one transaction use one open connection, and it goes back to the pool when the transaction has ended
/// (0099-24).
/// </summary>
public class TransactionConnectionTests(PostgreSqlFixture fixture, ITestOutputHelper output)
	: PostgreSqlDbTests(fixture, output)
{
	private const string SavePid = "insert into pids ( pid ) values ( pg_backend_pid() );";

	[Theory]
	[InlineData("Migration")]
	[InlineData("Deployment")]
	public async Task Deployment_and_sql_tests_pass_with_one_connection_in_the_pool(string transactionWrapLevel)
	{
		using TempProject project = new TempProject()
			.AddFile("settings.json", $$"""{ "TransactionWrapLevel": "{{transactionWrapLevel}}", "NumberOfThreadsForTestsRun": 4 }""")
			.AddFile("Migrations/001.migration.sql", $"create table pids ( pid int not null ); {SavePid}")
			.AddFile("Migrations/002.migration.sql", SavePid)
			.AddFile("Migrations/003.migration.sql", SavePid)
			// fails on the missing view and is retried.
			.AddFile("Code/a.sql", "create or replace view a as select x from c;")
			.AddFile("Code/c.sql", "create or replace view c as select 1 as x;")
			.AddFile("AfterDeploy/pid.sql", SavePid)
			.AddFile("Tests/One/setup.test.sql", SavePid)
			.AddFile("Tests/One/one.sql", "select count(distinct pid) as sessions from pids; select 'rows' as assert; select 1 as sessions;")
			.AddFile("Tests/two.sql", "select x from a; select 'has-rows' as assert;")
			.AddFile("Tests/three.sql", "select 'error' as expect, 'division by zero' as message; select 1/0;");

		// a second connection would wait for the first one, and fail after the timeout.
		string cnnString = new NpgsqlConnectionStringBuilder(DbCnnString) { MaxPoolSize = 1, Timeout = 5 }.ConnectionString;
		await using DbLiveBuilder builder = CreateBuilder(project).SetDbConnection(cnnString);

		await builder.CreateDeployer().DeployAsync(DeployParameters.Default);
		await builder.CreateTester().RunAllTestsAsync();

		// every transaction got the same session, also the ones of the SQL tests (Tests/One) and this query.
		IDbLiveDA da = builder.GetRequiredService<IDbLiveDA>();
		Assert.Equal(4, await da.ScalarAsync("select count(*) from pids where pid = pg_backend_pid()"));
		Assert.Equal(4, await da.ScalarAsync("select count(*) from pids"));
	}

	[Fact]
	public async Task Calls_in_a_transaction_use_one_session_and_a_call_after_it_does_not_wait_for_it()
	{
		string cnnString = new NpgsqlConnectionStringBuilder(DbCnnString) { MaxPoolSize = 1, Timeout = 5 }.ConnectionString;
		IDbLiveDA da = CreateBuilder().SetDbConnection(cnnString).GetRequiredService<IDbLiveDA>();

		foreach (bool commit in new[] { true, false })
		{
			await da.InTransactionAsync(commit, async () =>
			{
				await da.ExecuteSqlAsync("set application_name = 'from the transaction';");
				Assert.Equal(["from the transaction"], await da.ListAsync("select current_setting('application_name')"));
			});

			// the connection went back to the pool with a reset of its session.
			Assert.NotEqual(["from the transaction"], await da.ListAsync("select current_setting('application_name')"));
		}
	}

	[Fact]
	public async Task Call_after_the_connection_of_the_transaction_broke_fails_and_gets_no_other_session()
	{
		IDbLiveDA da = CreateBuilder().GetRequiredService<IDbLiveDA>();

		await da.InTransactionAsync(commit: false, async () =>
		{
			_ = await Assert.ThrowsAsync<DbLiveSqlException>(() => da.ExecuteSqlAsync("select pg_terminate_backend(pg_backend_pid());"));

			Assert.False(await da.IsTransactionUsableAsync());

			// on another session both would run outside the transaction, and the table would stay.
			DbLiveSqlException ex = await Assert.ThrowsAsync<DbLiveSqlException>(() => da.ExecuteSqlAsync("create table t ( x int );"));
			Assert.Equal("The connection of the transaction is broken, and the transaction ended with it.", ex.Message);
			_ = await Assert.ThrowsAsync<InvalidOperationException>(da.DbLiveInstalledAsync);
		});

		Assert.Equal(0, await da.ScalarAsync("select count(*) from pg_tables where tablename = 't'"));
	}

	[Fact]
	public async Task Call_after_the_transaction_was_aborted_fails_and_runs_nothing()
	{
		IDbLiveDA da = CreateBuilder().GetRequiredService<IDbLiveDA>();

		await da.InTransactionAsync(commit: false, async () =>
		{
			await da.ExecuteSqlAsync("create table t1 ( x int );");

			// as the timeout of the transaction does.
			Transaction.Current!.Rollback();

			_ = await Assert.ThrowsAsync<TransactionAbortedException>(da.IsTransactionUsableAsync);
			_ = await Assert.ThrowsAsync<TransactionAbortedException>(da.DbLiveInstalledAsync);
			DbLiveSqlException ex = await Assert.ThrowsAsync<DbLiveSqlException>(() => da.ExecuteSqlAsync("create table t2 ( x int );"));
			_ = Assert.IsType<TransactionAbortedException>(ex.InnerException);
		});

		Assert.Equal(0, await da.ScalarAsync("select count(*) from pg_tables where tablename in ('t1', 't2')"));
	}
}
