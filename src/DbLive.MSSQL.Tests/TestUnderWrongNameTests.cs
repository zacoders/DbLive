using DbLive.Adapter;
using DbLive.Testing;
using Microsoft.Data.SqlClient;
using System.Diagnostics;

namespace DbLive.MSSQL.Tests;

/// <summary>
/// 1002: a SQL test whose name is the one of a code object or a migration was deployed, and its rows stayed in the database, in production
/// too. Nothing found it: a test that does not run is not a failure. Its result set gives it away: the first column is <c>assert</c> or
/// <c>expect</c>.
/// </summary>
public class TestUnderWrongNameTests(SqlServerIntegrationFixture fixture, ITestOutputHelper output)
	: SqlServerDbTests(fixture, output)
{
	private const string Test = """
		insert into dbo.T ( Id ) values ( 1 );
		select Id from dbo.T;
		select 'rows' as assert;
		select 1 as Id;
		""";

	[Theory]
	[InlineData("Code/get_user_test.sql", "Migration")]
	[InlineData("Code/GetUserTests.sql", "Migration")]
	[InlineData("Code/GetUserTests.sql", "Deployment")]
	public async Task Test_in_the_Code_folder_fails_at_once_and_leaves_nothing(string path, string level)
	{
		using TempProject project = CreateProject(level).AddFile(path, Test);

		CodeDeploymentAggregateException ex = await Assert.ThrowsAsync<CodeDeploymentAggregateException>(() => DeployAsync(project));

		CodeDeploymentException codeEx = Assert.IsType<CodeDeploymentException>(Assert.Single(ex.InnerExceptions));
		DbLiveTestDeployedException inner = Assert.IsType<DbLiveTestDeployedException>(codeEx.InnerException);
		Assert.Equal(
			$"Deploy code file error. File path: {path}. The file is a SQL test, so it is not retried." + Environment.NewLine + inner.Message,
			codeEx.Message
		);
		Assert.Contains("whose first column is 'assert'", inner.Message);
		Assert.Contains("'<name>.test.sql'", inner.Message);
		Assert.Null(inner.InnerException);
		if (level == "Migration") Assert.Empty(await ListAsync("select Id from dbo.T"));

		// what the message says to do.
		File.Delete(Path.Combine(project.Path, path));
		_ = project.AddFile("Code/GetUser.test.sql", Test);
		await DeployAsync(project);
		TestRunResult result = await CreateBuilder(project).CreateTester().RunTestAsync(Output.WriteLine, "Code/GetUser.test.sql");

		Assert.True(result.IsSuccess, result.ErrorMessage);
		Assert.Empty(await ListAsync("select Id from dbo.T"));
	}

	[Theory]
	[InlineData("Migrations/002.users-check.sql")]
	[InlineData("Migrations/001.users-check.breaking.sql")]
	public async Task Test_in_the_Migrations_folder_fails_and_leaves_nothing(string path)
	{
		using TempProject project = CreateProject("Migration");
		await DeployAsync(project);
		_ = project.AddFile(path, Test);

		MigrationDeploymentException ex = await Assert.ThrowsAsync<MigrationDeploymentException>(async () =>
		{
			await DeployAsync(project);
			await DeployAsync(project, DeployParameters.Breaking);
		});

		DbLiveTestDeployedException inner = Assert.IsType<DbLiveTestDeployedException>(ex.InnerException);
		Assert.StartsWith($"Error deploying {path} file.", ex.Message);
		Assert.Contains(inner.Message, ex.Message);
		Assert.Empty(await ListAsync("select Id from dbo.T"));
		Assert.Equal(["1"], await ListAsync("select version from dblive.migration where status = 'applied'"));
	}

	[Theory]
	[InlineData("BeforeDeploy/check.sql", typeof(FolderDeploymentException))]
	[InlineData("AfterDeploy/check.sql", typeof(FolderDeploymentException))]
	[InlineData("Code/GetUser.breaking.sql", typeof(CodeDeploymentException))]
	[InlineData("Migrations/002.users-check.sql", typeof(MigrationDeploymentException))]
	public async Task Test_without_a_transaction_of_DbLive_fails_and_leaves_its_row(string path, Type error)
	{
		using TempProject project = CreateProject("Migration");
		await DeployAsync(project);
		_ = project.AddFile(path, Test);
		if (path.StartsWith("Migrations/"))
		{
			_ = project.AddFile(Path.ChangeExtension(path, ".settings.json"), """{ "TransactionWrapLevel": "None" }""");
		}

		Exception ex = await Assert.ThrowsAnyAsync<Exception>(async () =>
		{
			await DeployAsync(project);
			await DeployAsync(project, DeployParameters.Breaking);
		});

		Assert.IsType(error, ex);
		DbLiveTestDeployedException inner = Assert.IsType<DbLiveTestDeployedException>(ex.InnerException);
		Assert.Contains(path, ex.Message);
		Assert.Contains(inner.Message, ex.Message);
		Assert.Contains("stays in the database, if it ran without a transaction of DbLive", inner.Message);
		Assert.Equal(["1"], await ListAsync("select Id from dbo.T"));
	}

	// without the check the deployment fails too, but with the error that the test expects: nothing says that the file is a test.
	[Fact]
	public async Task Test_of_an_error_fails_as_a_test_with_its_error_inside()
	{
		using TempProject project = CreateProject("Migration").AddFile("Code/duplicate_user_test.sql", """
			insert into dbo.T ( Id ) values ( 1 );
			select 'error' as [Expect], 'PK_T' as message;
			insert into dbo.T ( Id ) values ( 1 );
			""");

		CodeDeploymentAggregateException ex = await Assert.ThrowsAsync<CodeDeploymentAggregateException>(() => DeployAsync(project));

		DbLiveTestDeployedException inner = Assert.IsType<DbLiveTestDeployedException>(Assert.Single(ex.InnerExceptions).InnerException);
		Assert.Contains("whose first column is 'Expect'", inner.Message);
		Assert.Equal(2627, Assert.IsType<SqlException>(inner.InnerException).Number);
		Assert.Empty(await ListAsync("select Id from dbo.T"));
	}

	[Fact]
	public async Task Test_in_a_later_batch_is_found()
	{
		using TempProject project = CreateProject("Migration")
			.AddFile("Code/get_user_test.sql", "insert into dbo.T ( Id ) values ( 2 );\ngo\n" + Test + "\ngo\n");

		CodeDeploymentAggregateException ex = await Assert.ThrowsAsync<CodeDeploymentAggregateException>(() => DeployAsync(project));

		_ = Assert.IsType<DbLiveTestDeployedException>(Assert.Single(ex.InnerExceptions).InnerException);
		Assert.Empty(await ListAsync("select Id from dbo.T"));
	}

	[Theory]
	[InlineData("select Id from dbo.T;")]
	[InlineData("-- select 'rows' as assert;\nselect 1 as x;")]
	// a test looks at the first column too.
	[InlineData("select 1 as x, 'rows' as assert;")]
	[InlineData("select 'rows' as assert_type;")]
	// not a result set of the script: it creates the procedure and does not call it.
	[InlineData("exec ( 'create or alter procedure dbo.p as select ''rows'' as assert;' );")]
	public async Task Script_that_is_not_a_test_is_deployed(string script)
	{
		using TempProject project = CreateProject("Migration").AddFile("Code/a.sql", script + "\ninsert into dbo.T ( Id ) values ( 1 );");

		await DeployAsync(project);

		Assert.Equal(["1"], await ListAsync("select Id from dbo.T"));
	}

	[Fact]
	public async Task Assert_in_the_setup_file_is_ignored()
	{
		using TempProject project = CreateProject("Migration")
			.AddFile("Tests/setup.test.sql", "insert into dbo.T ( Id ) values ( 1 );\nselect 'has-rows' as assert;")
			.AddFile("Tests/users.sql", "select Id from dbo.T;\nselect 'has-rows' as assert;");

		await DeployAsync(project);
		TestRunResult result = await CreateBuilder(project).CreateTester().RunTestAsync(Output.WriteLine, "Tests/users.sql");

		Assert.True(result.IsSuccess, result.ErrorMessage);
	}

	// SqlClient starts the command timeout of a reader again on every result set, so this script ran to its end, 2.4 seconds.
	// raiserror with nowait sends the result set: SQL Server keeps a small one until the end of the batch.
	[Fact]
	public async Task Timeout_is_of_the_whole_script_also_with_a_reader()
	{
		const string part = "select 1 as x; raiserror( '', 0, 1 ) with nowait; waitfor delay '00:00:00.8';\n";
		using TempProject project = CreateProject("Migration");
		await DeployAsync(project);
		IDbLiveDA da = CreateBuilder(project).GetRequiredService<IDbLiveDA>();

		long started = Stopwatch.GetTimestamp();
		ExecutionTimeoutException ex = await Assert.ThrowsAsync<ExecutionTimeoutException>(() => da.ExecuteNonQueryAsync(
			"-- expect\n" + part + part + part + "insert into dbo.T ( Id ) values ( 1 );",
			TranIsolationLevel.ReadCommitted,
			TimeSpan.FromSeconds(1)
		));

		Assert.Equal(TimeSpan.FromSeconds(1), ex.Timeout);
		Assert.InRange(Stopwatch.GetElapsedTime(started), TimeSpan.FromSeconds(0.9), TimeSpan.FromSeconds(2.2));
		Assert.Empty(await ListAsync("select Id from dbo.T"));
	}

	[Theory]
	[InlineData("")]
	// with a reader.
	[InlineData("-- expect\n")]
	public async Task Error_of_a_script_that_is_not_a_test_is_its_own(string comment)
	{
		using TempProject project = CreateProject("Migration")
			.AddFile("Migrations/002.migration.sql", $"{comment}select 1 as x;\ninsert into dbo.T ( Id ) values ( 1 ), ( 1 );");

		MigrationDeploymentException ex = await Assert.ThrowsAsync<MigrationDeploymentException>(() => DeployAsync(project));

		DbLiveSqlException inner = Assert.IsType<DbLiveSqlException>(ex.InnerException);
		Assert.Contains("Msg 2627", inner.SqlError);
		Assert.Contains("The batch starts at line 1 of the file.", inner.SqlError);
		Assert.Contains("Msg 2627", ex.Message);
		Assert.Empty(await ListAsync("select Id from dbo.T"));
	}

	// a script without the word runs with ExecuteNonQueryAsync, which gives all its errors. A reader stops at the first one after a result set.
	[Fact]
	public async Task Script_without_the_word_gives_all_its_errors()
	{
		using TempProject project = CreateProject("Migration");
		await DeployAsync(project);
		IDbLiveDA da = CreateBuilder(project).GetRequiredService<IDbLiveDA>();

		DbLiveSqlException ex = await Assert.ThrowsAsync<DbLiveSqlException>(
			() => da.ExecuteSqlAsync("select 1 as x; raiserror( 'first', 16, 1 ); select 2 as x; raiserror( 'second', 16, 1 );")
		);

		Assert.Contains("first", ex.SqlError);
		Assert.Contains("second", ex.SqlError);
	}

	private static TempProject CreateProject(string level) => new TempProject()
		.AddFile("settings.json", $$"""{ "TransactionWrapLevel": "{{level}}" }""")
		.AddFile("Migrations/001.migration.sql", "create table dbo.T ( Id int not null constraint PK_T primary key );");

	/// <summary>A builder reads the project once: a new build of the folder takes a new builder.</summary>
	private Task DeployAsync(TempProject project, DeployParameters? parameters = null) =>
		CreateBuilder(project).CreateDeployer().DeployAsync(parameters ?? DeployParameters.Default);

	private Task<List<string>> ListAsync(string query) => CreateBuilder().GetRequiredService<IDbLiveDA>().ListAsync(query);
}
