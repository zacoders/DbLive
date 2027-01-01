using DbLive.Adapter;
using DbLive.Project;
using DbLive.Testing;
using Microsoft.Data.SqlClient;

namespace DbLive.MSSQL.Tests;

/// <summary>
/// 0099-22: a script that leaves on a setting with which SQL Server does not run the statements after it, and raises no error. The
/// statements of DbLive after the script were not run either: its check of the transaction, its commit and its rollback. After
/// <c>NOEXEC</c>, a known way to skip the rest of a script, DbLive turns the setting off and goes on. <c>SHOWPLAN</c> fails the script.
/// </summary>
public class ScriptLeavesExecutionOffTests(SqlServerIntegrationFixture fixture, ITestOutputHelper output)
	: SqlServerDbTests(fixture, output)
{
	private const string Table = "create table dbo.T ( Id int not null primary key );";

	private const string ShowPlanStart = "The script left SHOWPLAN on: ";

	[Theory]
	[InlineData("noexec", "Migration")]
	[InlineData("noexec", "Deployment")]
	[InlineData("noexec", "None")]
	[InlineData("parseonly", "Migration")]
	[InlineData("fmtonly", "Migration")]
	// it runs the statements, and adds a plan after the rows of each.
	[InlineData("statistics xml", "Migration")]
	public async Task Migration_that_leaves_the_setting_on_is_applied(string setting, string level)
	{
		using TempProject project = CreateProject(level)
			.AddFile("Migrations/002.migration.sql", $"insert into dbo.T ( Id ) values ( 2 );\ngo\nset {setting} on;")
			.AddFile("Migrations/003.migration.sql", "insert into dbo.T ( Id ) values ( 3 );");

		// the second deployment has nothing to do.
		for (int run = 1; run <= 2; run++)
		{
			await DeployAsync(project);

			Assert.Equal(["2", "3"], await ListWithoutPoolAsync("select Id from dbo.T order by Id"));
			Assert.Equal(["1", "2", "3"], await ListWithoutPoolAsync("select version from dblive.migration where status = 'applied' order by version"));
		}
	}

	[Fact]
	public async Task Noexec_skips_the_rest_of_the_script_only()
	{
		using TempProject project = CreateProject("Migration")
			.AddFile("Migrations/002.migration.sql", """
				insert into dbo.T ( Id ) values ( 2 );
				go
				if exists ( select * from dbo.T ) set noexec on;
				go
				insert into dbo.T ( Id ) values ( 20 );
				""")
			.AddFile("Migrations/003.migration.sql", "insert into dbo.T ( Id ) values ( 3 );");

		await DeployAsync(project);

		Assert.Equal(["2", "3"], await ListWithoutPoolAsync("select Id from dbo.T order by Id"));
	}

	[Theory]
	// 2.0.0 recorded the file as applied without its object: the commit of its transaction was not run.
	[InlineData("noexec", "Migration")]
	[InlineData("noexec", "Deployment")]
	[InlineData("parseonly", "Migration")]
	[InlineData("fmtonly", "Migration")]
	public async Task Code_file_that_leaves_the_setting_on_is_applied(string setting, string level)
	{
		using TempProject project = CreateProject(level)
			.AddFile("Code/a.sql", $"create or alter view dbo.v1 as select 1 as x;\ngo\nset {setting} on;")
			.AddFile("Code/c.sql", "create or alter view dbo.v2 as select 2 as x;");

		await DeployAsync(project);

		// a session of its own: a lock left by the file would stop it.
		Assert.Equal(["v1", "v2"], await ListWithoutPoolAsync("select name from sys.views order by name"));
		Assert.Equal(["code/a.sql", "code/c.sql"], await ListWithoutPoolAsync("select relative_path from dblive.code where status = 'applied' order by relative_path"));
	}

	[Fact]
	public async Task Test_and_its_setup_that_leave_noexec_on_pass_and_leave_nothing()
	{
		using TempProject project = CreateProject("Migration")
			.AddFile("Tests/setup.test.sql", "insert into dbo.T ( Id ) values ( 1 );\ngo\nset noexec on;")
			.AddFile("Tests/noexec.sql", """
				insert into dbo.T ( Id ) values ( 2 );
				select Id from dbo.T order by Id;
				select assert = 'rows';
				select Id from ( values ( 1 ), ( 2 ) ) v ( Id );
				set noexec on;
				""");

		await DeployAsync(project);
		TestRunResult result = await CreateBuilder(project).CreateTester().RunTestAsync(Output.WriteLine, "Tests/noexec.sql");

		Assert.True(result.IsSuccess, result.ErrorMessage);
		Assert.Empty(await ListWithoutPoolAsync("select Id from dbo.T"));
	}

	[Theory]
	// 2.0.0 found nothing: the deployment succeeded, and the row was gone.
	[InlineData("noexec", "", typeof(DbLiveTransactionLeftOpenException))]
	[InlineData("parseonly", "", typeof(DbLiveTransactionLeftOpenException))]
	[InlineData("fmtonly", "", typeof(DbLiveTransactionLeftOpenException))]
	// SQL Server does not run the COMMIT.
	[InlineData("noexec", "\ngo\ncommit;", typeof(DbLiveTransactionLeftOpenException))]
	[InlineData("showplan_xml", "\ngo\ncommit;", typeof(DbLiveShowPlanLeftOnException))]
	// an error of the script is the error to throw.
	[InlineData("noexec", "\ngo\nselect from;", typeof(DbLiveSqlException))]
	[InlineData("showplan_xml", "\ngo\nselect from;", typeof(DbLiveSqlException))]
	public async Task Transaction_left_open_without_a_transaction_of_DbLive_is_rolled_back(string setting, string end, Type error)
	{
		using TempProject project = CreateProject("Migration");
		await DeployAsync(project);
		IDbLiveDA da = CreateBuilder(project).GetRequiredService<IDbLiveDA>();

		Exception ex = await Assert.ThrowsAnyAsync<Exception>(
			() => da.ExecuteSqlAsync($"begin tran; insert into dbo.T ( Id ) values ( 1 );\ngo\nset {setting} on;{end}")
		);

		Assert.IsType(error, ex);
		Assert.Empty(await ListWithoutPoolAsync("select Id from dbo.T"));
	}

	[Theory]
	[InlineData("showplan_xml", "Migration")]
	[InlineData("showplan_all", "Migration")]
	[InlineData("showplan_text", "Migration")]
	[InlineData("showplan_xml", "Deployment")]
	public async Task Migration_that_leaves_showplan_on_fails_and_leaves_nothing(string setting, string level)
	{
		using TempProject project = CreateProject(level);
		await DeployAsync(project);
		_ = project.AddFile("Migrations/002.migration.sql", $"insert into dbo.T ( Id ) values ( 2 );\ngo\nset {setting} on;");

		MigrationDeploymentException ex = await Assert.ThrowsAsync<MigrationDeploymentException>(() => DeployAsync(project));

		DbLiveShowPlanLeftOnException inner = Assert.IsType<DbLiveShowPlanLeftOnException>(ex.InnerException);
		Assert.StartsWith("Error deploying Migrations/002.migration.sql file.", ex.Message);
		Assert.Contains(inner.Message, ex.Message);
		Assert.StartsWith(ShowPlanStart, inner.Message);
		Assert.Contains(MsSqlDA.LeftOpenInTransaction, inner.Message);
		Assert.Empty(await ListWithoutPoolAsync("select Id from dbo.T"));
		Assert.Equal(["1"], await ListWithoutPoolAsync("select version from dblive.migration where status = 'applied'"));

		// what the message says to do.
		_ = project.AddFile("Migrations/002.migration.sql", "insert into dbo.T ( Id ) values ( 2 );");
		await DeployAsync(project);
		Assert.Equal(["2"], await ListWithoutPoolAsync("select Id from dbo.T"));
	}

	[Theory]
	[InlineData("BeforeDeploy/plan.sql")]
	[InlineData("AfterDeploy/plan.sql")]
	public async Task Script_without_a_transaction_that_leaves_showplan_on_fails_and_keeps_what_ran_before(string path)
	{
		using TempProject project = CreateProject("Migration");
		await DeployAsync(project);
		_ = project.AddFile(path, "insert into dbo.T ( Id ) values ( 1 );\ngo\nset showplan_xml on;\ngo\ninsert into dbo.T ( Id ) values ( 2 );");

		FolderDeploymentException ex = await Assert.ThrowsAsync<FolderDeploymentException>(() => DeployAsync(project));

		DbLiveShowPlanLeftOnException inner = Assert.IsType<DbLiveShowPlanLeftOnException>(ex.InnerException);
		Assert.Contains(path, ex.Message);
		Assert.Contains(MsSqlDA.ShowPlanWithoutTransaction, inner.Message);
		Assert.Equal(["1"], await ListWithoutPoolAsync("select Id from dbo.T"));
	}

	[Theory]
	[InlineData("Migration")]
	[InlineData("Deployment")]
	public async Task Code_file_that_leaves_showplan_on_fails_at_once_and_leaves_nothing(string level)
	{
		using TempProject project = CreateProject(level);
		await DeployAsync(project);
		_ = project
			.AddFile("Code/a.sql", "create or alter view dbo.v1 as select 1 as x;\ngo\nset showplan_xml on;")
			.AddFile("Code/c.sql", "create or alter view dbo.v2 as select 2 as x;");

		CodeDeploymentAggregateException ex = await Assert.ThrowsAsync<CodeDeploymentAggregateException>(() => DeployAsync(project));

		CodeDeploymentException codeEx = Assert.IsType<CodeDeploymentException>(Assert.Single(ex.InnerExceptions));
		DbLiveShowPlanLeftOnException inner = Assert.IsType<DbLiveShowPlanLeftOnException>(codeEx.InnerException);
		Assert.Equal(
			"Deploy code file error. File path: Code/a.sql. The file left SHOWPLAN on, so it is not retried." + Environment.NewLine + inner.Message,
			codeEx.Message
		);
		// with Migration the other file ran in a transaction of its own.
		string[] views = level == "Deployment" ? [] : ["v2"];
		Assert.Equal(views, await ListWithoutPoolAsync("select name from sys.views"));
		Assert.DoesNotContain("code/a.sql", await ListWithoutPoolAsync("select relative_path from dblive.code"));
	}

	[Fact]
	public async Task Test_whose_setup_leaves_showplan_on_fails()
	{
		using TempProject project = CreateProject("Migration")
			.AddFile("Tests/setup.test.sql", "insert into dbo.T ( Id ) values ( 1 );\ngo\nset showplan_xml on;")
			.AddFile("Tests/plain.sql", "select 1 as x;\nselect assert = 'has-rows';");

		await DeployAsync(project);
		TestRunResult result = await CreateBuilder(project).CreateTester().RunTestAsync(Output.WriteLine, "Tests/plain.sql");

		Assert.False(result.IsSuccess);
		Assert.StartsWith("Setup file error (Tests/setup.test.sql): " + ShowPlanStart, result.ErrorMessage);
		Assert.Empty(await ListWithoutPoolAsync("select Id from dbo.T"));
	}

	// what the COMMIT of the script committed stays: the error that says so comes first.
	[Fact]
	public async Task Migration_that_ends_its_transaction_and_leaves_showplan_on_fails_with_the_end_of_the_transaction()
	{
		using TempProject project = CreateProject("Migration")
			.AddFile("Migrations/002.migration.sql", "insert into dbo.T ( Id ) values ( 2 ); commit;\ngo\nset showplan_xml on;");

		MigrationDeploymentException ex = await Assert.ThrowsAsync<MigrationDeploymentException>(() => DeployAsync(project));

		_ = Assert.IsType<DbLiveTransactionEndedException>(ex.InnerException);
		Assert.Equal(["2"], await ListWithoutPoolAsync("select Id from dbo.T"));
	}

	private static TempProject CreateProject(string level) => new TempProject()
		.AddFile("settings.json", $$"""{ "TransactionWrapLevel": "{{level}}" }""")
		.AddFile("Migrations/001.migration.sql", Table);

	/// <summary>A builder reads the project once: a new build of the folder takes a new builder.</summary>
	private Task DeployAsync(TempProject project) => CreateBuilder(project).CreateDeployer().DeployAsync(DeployParameters.Default);

	/// <summary>
	/// The first column of the query, in a session outside the pool that does not wait for a lock: a pooled connection could get the
	/// session of the script, whose reset would roll back the transaction it left open and release its locks.
	/// </summary>
	private async Task<List<string>> ListWithoutPoolAsync(string query)
	{
		await using SqlConnection cnn = new(new SqlConnectionStringBuilder(DbCnnString) { Pooling = false }.ConnectionString);
		await cnn.OpenAsync();
		await using SqlCommand cmd = new($"set lock_timeout 0; {query};", cnn);
		await using SqlDataReader reader = await cmd.ExecuteReaderAsync();

		List<string> values = [];
		while (await reader.ReadAsync())
		{
			values.Add(Convert.ToString(reader[0])!);
		}

		return values;
	}
}
