using DbLive.Adapter;
using DbLive.Deployers.Folder;
using DbLive.Deployers.Migrations;
using DbLive.Testing;
using Microsoft.Data.SqlClient;

namespace DbLive.MSSQL.Tests;


/// <summary>
/// The timeout of a script is the timeout of the whole file, not of each <c>GO</c> batch: each batch gets the time left of the file as
/// its command timeout. A script that runs out of it fails with <see cref="ExecutionTimeoutException"/>; the timeout error of SqlClient
/// (SqlException -2 "Execution Timeout Expired") is its inner exception, and there is none when the time ran out between two batches.
/// DbLive cancels a SQL test when its time runs out: the inner exception is the cancel then.
/// </summary>
public class CommandTimeoutTests(SqlServerIntegrationFixture fixture, ITestOutputHelper output)
	: SqlServerDbTests(fixture, output)
{
	private const string TimeoutMessage = "Execution Timeout Expired. The script ran longer than its timeout of";

	[Fact]
	public async Task Command_timeout_of_a_migration_is_in_the_exception()
	{
		// without a transaction only the command timeout applies, not the timeout of the transaction.
		using TempProject project = new TempProject()
			.AddFile("Migrations/001.migration.sql", "waitfor delay '00:00:10';")
			.AddFile("Migrations/001.migration.settings.json", """{ "TransactionWrapLevel": "None", "Timeout": "00:00:01" }""");

		DbLiveBuilder builder = CreateBuilder(project);

		MigrationDeploymentException ex = await Assert.ThrowsAsync<MigrationDeploymentException>(
			() => builder.CreateDeployer().DeployAsync(DeployParameters.Default)
		);

		Assert.Contains("001.migration.sql", ex.Message);
		Assert.Contains($"{TimeoutMessage} 00:00:01.", ex.Message);
		ExecutionTimeoutException timeoutEx = Assert.IsType<ExecutionTimeoutException>(ex.InnerException);
		Assert.Equal(TimeSpan.FromSeconds(1), timeoutEx.Timeout);
		Assert.Equal(-2, Assert.IsType<SqlException>(timeoutEx.InnerException).Number);
	}

	[Fact]
	public async Task Command_timeout_of_a_sql_test_is_in_its_error()
	{
		using TempProject project = new TempProject()
			.AddFile("settings.json", """{ "UnitTestItemTimeout": "00:00:01" }""")
			.AddFile("Tests/slow.sql", "waitfor delay '00:00:10';");

		DbLiveBuilder builder = CreateBuilder(project);
		await builder.CreateDeployer().DeployAsync(DeployParameters.Default);

		TestRunResult result = await builder.CreateTester().RunTestAsync(Output.WriteLine, "Tests/slow.sql");

		Assert.False(result.IsSuccess);
		Assert.Contains($"{TimeoutMessage} 00:00:01.", result.ErrorMessage);
		Assert.Contains($"{TimeoutMessage} 00:00:01.", result.Output);
		_ = Assert.IsType<ExecutionTimeoutException>(result.Exception);
	}

	// 0.8 seconds each. raiserror with nowait sends the result set: SQL Server keeps a small one until the end of the batch.
	private const string TwoResultSets = """
		select 1 as x; raiserror( '', 0, 1 ) with nowait; waitfor delay '00:00:00.8';
		select 2 as x; raiserror( '', 0, 1 ) with nowait; waitfor delay '00:00:00.8';
		""";

	// a row takes about 0.1 seconds of CPU time, all 60 several seconds. SQL Server sends a row when it is ready: two do not fit into a
	// network packet.
	// A row must take less than the timeout, also on a busy machine: the command timeout alone would stop a longer one.
	private const string SlowRows = """
		select n.value, replicate( 'x', 8000 ) as filler, c.cnt
		from generate_series( 1, 60 ) n
		cross apply (
			select count_big(*) as cnt
			from ( select top ( 600 ) object_id from sys.all_columns ) a
			cross join ( select top ( 600 ) object_id from sys.all_columns ) b
			where checksum( a.object_id, b.object_id, n.value ) <> 0
		) c
		option ( maxdop 1, loop join, force order );
		""";

	// 1003: SqlClient starts the command timeout again in every call of the reader. The first test passed after 1.6 seconds, the second one
	// ran to its end and failed then with the timeout of its transaction, 2 seconds, which does not stop a script.
	[Theory]
	[InlineData(TwoResultSets)]
	[InlineData(SlowRows)]
	public async Task Timeout_of_a_sql_test_is_of_the_whole_file_whatever_it_returns(string script)
	{
		using TempProject project = new TempProject()
			.AddFile("settings.json", """{ "UnitTestItemTimeout": "00:00:01" }""")
			.AddFile("Tests/slow.sql", $"{script}\nselect 'no-error' as assert;");

		DbLiveBuilder builder = CreateBuilder(project);
		await builder.CreateDeployer().DeployAsync(DeployParameters.Default);

		TestRunResult result = await builder.CreateTester().RunTestAsync(Output.WriteLine, "Tests/slow.sql");

		Assert.False(result.IsSuccess);
		Assert.Equal($"{TimeoutMessage} 00:00:01.", result.ErrorMessage);
		_ = Assert.IsType<ExecutionTimeoutException>(result.Exception);
	}

	[Fact]
	public async Task Command_timeout_of_a_setup_file_names_the_setup_file()
	{
		using TempProject project = new TempProject()
			.AddFile("settings.json", """{ "UnitTestItemTimeout": "00:00:01" }""")
			.AddFile("Tests/Orders/setup.test.sql", "waitfor delay '00:00:10';")
			.AddFile("Tests/Orders/select.sql", "select 1;");

		DbLiveBuilder builder = CreateBuilder(project);
		await builder.CreateDeployer().DeployAsync(DeployParameters.Default);

		TestRunResult result = await builder.CreateTester().RunTestAsync(Output.WriteLine, "Tests/Orders/select.sql");

		Assert.False(result.IsSuccess);
		Assert.StartsWith($"Setup file error (Tests/Orders/setup.test.sql): {TimeoutMessage} 00:00:01.", result.ErrorMessage);
		_ = Assert.IsType<ExecutionTimeoutException>(result.Exception);
	}

	[Fact]
	public async Task Code_file_whose_batches_together_run_longer_than_its_timeout_fails_and_leaves_none_of_them()
	{
		// each batch fits into the timeout, both together do not: the last one gets the time left of the file, at most 2 seconds.
		// Not 2 seconds for the last one: waitfor may end up to 0.15 seconds early, and the time left is rounded up, so two batches of
		// 2 seconds can both run to their end.
		using TempProject project = new TempProject()
			.AddFile("settings.json", """{ "CodeItemTimeout": "00:00:03" }""")
			.AddFile("Code/a.sql", "create or alter view dbo.v1 as select 1 as x;\ngo\nwaitfor delay '00:00:02';\ngo\nwaitfor delay '00:00:02.500';");

		DbLiveBuilder builder = CreateBuilder(project);

		CodeDeploymentAggregateException ex = await Assert.ThrowsAsync<CodeDeploymentAggregateException>(
			() => builder.CreateDeployer().DeployAsync(DeployParameters.Default)
		);

		CodeDeploymentException codeEx = Assert.IsType<CodeDeploymentException>(Assert.Single(ex.InnerExceptions));
		Assert.Equal($"Deploy code file error. File path: Code/a.sql{Environment.NewLine}{TimeoutMessage} 00:00:03.", codeEx.Message);
		ExecutionTimeoutException timeoutEx = Assert.IsType<ExecutionTimeoutException>(codeEx.InnerException);
		Assert.Equal($"{TimeoutMessage} 00:00:03.", timeoutEx.Message);
		Assert.Equal(-2, Assert.IsType<SqlException>(timeoutEx.InnerException).Number);

		IDbLiveDA da = builder.GetRequiredService<IDbLiveDA>();
		Assert.Empty(await da.ListAsync("select name from sys.views"));
		// a failure writes no row.
		Assert.Empty(await da.ListAsync("select relative_path from dblive.code"));
	}

	[Fact]
	public async Task Code_file_whose_time_runs_out_between_two_batches_fails_the_same_way()
	{
		// the first batch gets 3 seconds (2.1 rounded up) and ends after 2.5 seconds, past the time of the file: the second one does not run.
		using TempProject project = new TempProject()
			.AddFile("settings.json", """{ "CodeItemTimeout": "00:00:02.1" }""")
			.AddFile("Code/a.sql", "create or alter view dbo.v1 as select 1 as x;\ngo\nwaitfor delay '00:00:02.500';\ngo\ncreate or alter view dbo.v2 as select 1 as x;");

		DbLiveBuilder builder = CreateBuilder(project);

		CodeDeploymentAggregateException ex = await Assert.ThrowsAsync<CodeDeploymentAggregateException>(
			() => builder.CreateDeployer().DeployAsync(DeployParameters.Default)
		);

		CodeDeploymentException codeEx = Assert.IsType<CodeDeploymentException>(Assert.Single(ex.InnerExceptions));
		ExecutionTimeoutException timeoutEx = Assert.IsType<ExecutionTimeoutException>(codeEx.InnerException);
		Assert.Equal($"{TimeoutMessage} 00:00:02.1000000.", timeoutEx.Message);
		Assert.Null(timeoutEx.InnerException);

		IDbLiveDA da = builder.GetRequiredService<IDbLiveDA>();
		Assert.Empty(await da.ListAsync("select name from sys.views"));
	}

	[Fact]
	public async Task Code_file_whose_batches_together_fit_into_its_timeout_deploys()
	{
		using TempProject project = new TempProject()
			.AddFile("settings.json", """{ "CodeItemTimeout": "00:00:03" }""")
			.AddFile("Code/a.sql", "waitfor delay '00:00:01';\ngo\nwaitfor delay '00:00:01';\ngo\ncreate or alter view dbo.v1 as select 1 as x;");

		DbLiveBuilder builder = CreateBuilder(project);

		await builder.CreateDeployer().DeployAsync(DeployParameters.Default);

		Assert.Equal(["v1"], await builder.GetRequiredService<IDbLiveDA>().ListAsync("select name from sys.views"));
	}

	[Fact]
	public async Task AfterDeploy_file_whose_batches_together_run_longer_than_its_timeout_fails()
	{
		using TempProject project = new TempProject()
			.AddFile("settings.json", """{ "AfterDeployFolderTimeout": "00:00:03" }""")
			.AddFile("AfterDeploy/a.sql", "waitfor delay '00:00:02';\ngo\nwaitfor delay '00:00:02.500';");

		DbLiveBuilder builder = CreateBuilder(project);

		FolderDeploymentException ex = await Assert.ThrowsAsync<FolderDeploymentException>(
			() => builder.CreateDeployer().DeployAsync(DeployParameters.Default)
		);

		Assert.Equal($"""
			Error deploying AfterDeploy/a.sql file.
			{TimeoutMessage} 00:00:03.
			""".ReplaceLineEndings(), ex.Message.ReplaceLineEndings());
		ExecutionTimeoutException timeoutEx = Assert.IsType<ExecutionTimeoutException>(ex.InnerException);
		Assert.Equal(-2, Assert.IsType<SqlException>(timeoutEx.InnerException).Number);
	}
}
