using DbLive.Adapter;
using DbLive.Deployers.Testing;
using DbLive.Project;
using DbLive.Testing;
using Microsoft.Data.SqlClient;

namespace DbLive.MSSQL.Tests;

/// <summary>
/// 1011: a script that runs <c>EXECUTE AS</c> and does not go back with <c>REVERT</c>. SQL Server raises no error for it, but kills the
/// session when the pool gives it to the next script, which failed with <c>Cannot continue the execution because the session is in the
/// kill state</c>. Now the script itself fails, unless it failed already or its test expects an error, and the next one runs.
/// </summary>
public class ScriptLeavesUserTests(SqlServerIntegrationFixture fixture, ITestOutputHelper output)
	: SqlServerDbTests(fixture, output)
{
	private const string Start = "The script did not go back to its user: ";

	private const string NoError = "select 'no-error' as assert;";

	private const string Expect = "select 'error' as expect, 'boom' as message;";

	private const string Users = """
		create user U1 without login;
		create user U2 without login;
		grant impersonate on user::U2 to U1;
		grant execute to U1;
		grant execute to U2;
		grant select to U1;
		grant select to U2;
		create table dbo.T ( Id int not null primary key );
		""";

	// each leaves another user than the one of the connection.
	private static readonly Dictionary<string, string> LeaveUser = new()
	{
		["user"] = "execute as user = 'U1';",
		["nested"] = "execute as user = 'U1'; execute as user = 'U2';",
		["one-revert-too-few"] = "execute as user = 'U1'; execute as user = 'U2'; revert;",
		// the same name as before it, and for the login also the same tokens.
		["same-user"] = "execute as user = 'dbo';",
		["same-login"] = "execute as login = 'sa';",
		// REVERT cannot go back from these two.
		["no-revert"] = "execute as user = 'U1' with no revert;",
		["other-database"] = "execute as login = 'sa'; use tempdb;",
	};

	[Fact]
	public async Task Test_that_ends_without_an_error_fails_and_the_next_one_passes()
	{
		Dictionary<string, string> tests = LeaveUser.ToDictionary(t => t.Key, t => $"{t.Value} {NoError}");

		foreach ((string name, TestRunResult result) in await RunEachBeforeAnotherAsync(tests))
		{
			Assert.False(result.IsSuccess, name);
			Assert.StartsWith(Start, result.ErrorMessage);
			_ = Assert.IsType<DbLiveUserNotRevertedException>(result.Exception);
		}
	}

	[Theory]
	// the error skips a REVERT after it, so the test is not to blame. The usual handler, which rolls back; an error that leaves the
	// transaction; one that dooms it.
	[InlineData("exec dbo.RollsBack;")]
	[InlineData("exec dbo.Fails;")]
	[InlineData("set xact_abort on; exec dbo.Fails;")]
	public async Task Test_that_expects_the_error_passes_and_so_does_the_next_one(string act)
	{
		// in tempdb there is no procedure of the project.
		Dictionary<string, string> tests = LeaveUser.ToDictionary(
			t => t.Key,
			t => $"{t.Value} {Expect} {(t.Key == "other-database" ? "if @@trancount > 0 rollback; throw 50001, 'boom', 1;" : act)}"
		);

		foreach ((string name, TestRunResult result) in await RunEachBeforeAnotherAsync(tests))
		{
			Assert.True(result.IsSuccess, $"{name}: {result.ErrorMessage}");
		}
	}

	[Fact]
	public async Task Test_that_fails_for_another_reason_keeps_its_message_and_the_next_one_passes()
	{
		Dictionary<string, string> tests = [];
		foreach ((string name, string sql) in LeaveUser)
		{
			tests[$"{name}-open"] = $"{sql} begin transaction; {NoError}";
			tests[$"{name}-ended"] = $"{sql} rollback; {NoError}";
			tests[$"{name}-error"] = $"{sql} throw 50001, 'boom', 1;";
		}

		foreach ((string name, TestRunResult result) in await RunEachBeforeAnotherAsync(tests))
		{
			string expected = name.EndsWith("-open") ? UnitTestItemRunner.TransactionLeftOpenMessage
				: name.EndsWith("-ended") ? UnitTestItemRunner.TransactionEndedMessage
				: "boom";

			Assert.False(result.IsSuccess, name);
			Assert.Equal(expected, result.ErrorMessage);
		}
	}

	[Fact]
	public async Task Test_that_goes_back_to_its_user_passes()
	{
		Dictionary<string, string> tests = new()
		{
			["revert"] = $"execute as user = 'U1'; exec dbo.Works; revert; {NoError}",
			["nested"] = $"execute as user = 'U1'; execute as user = 'U2'; exec dbo.Works; revert; revert; {NoError}",
			// goes back by itself, also after an error: the form that the message and the docs name.
			["exec-as"] = $"exec ('exec dbo.Works') as user = 'U1'; {NoError}",
			["exec-as-error"] = $"{Expect} exec ('exec dbo.RollsBack') as user = 'U1';",
			["exec-as-user"] = """
				exec ('select user_name() as Name') as user = 'U1';
				select 'rows' as assert;
				select N'U1' as Name;
				""",
			// SQL Server ends the EXECUTE AS of a procedure.
			["in-procedure"] = $"exec dbo.LeavesUser; exec dbo.RunsAsUser; {NoError}",
		};

		foreach ((string name, TestRunResult result) in await RunEachBeforeAnotherAsync(tests))
		{
			Assert.True(result.IsSuccess, $"{name}: {result.ErrorMessage}");
		}
	}

	[Theory]
	[InlineData("", Start)]
	[InlineData(" rollback;", UnitTestItemRunner.TransactionEndedMessage)]
	[InlineData(" throw 50001, 'boom', 1;", "boom")]
	// a setting with which SQL Server does not run the check: DbLive turns it off first.
	[InlineData("\ngo\nset noexec on;", Start)]
	public async Task Setup_file_fails_its_own_test_and_the_next_one_passes(string end, string message)
	{
		foreach ((string name, string sql) in LeaveUser)
		{
			using TempProject project = CreateProject()
				.AddFile($"Tests/{name}/setup.test.sql", sql + end)
				.AddFile($"Tests/{name}/test.sql", NoError)
				.AddFile("Tests/next.sql", NoError);
			DbLiveBuilder builder = CreateBuilder(project);
			await builder.CreateDeployer().DeployAsync(DeployParameters.Default);
			IDbLiveTester tester = builder.CreateTester();

			TestRunResult result = await tester.RunTestAsync(Output.WriteLine, $"Tests/{name}/test.sql");
			TestRunResult next = await tester.RunTestAsync(Output.WriteLine, "Tests/next.sql");

			Assert.False(result.IsSuccess, name);
			Assert.StartsWith(
				message == UnitTestItemRunner.TransactionEndedMessage ? message : $"Setup file error (Tests/{name}/setup.test.sql): {message}",
				result.ErrorMessage
			);
			Assert.True(next.IsSuccess, $"after {name}: {next.ErrorMessage}");
		}
	}

	[Theory]
	[InlineData("Migration", "nothing of the script stays")]
	[InlineData("Deployment", "nothing of the script stays")]
	[InlineData("None", "What the script did stays")]
	public async Task Migration_fails_and_is_not_applied(string level, string whatStays)
	{
		foreach ((string name, string sql) in LeaveUser)
		{
			using TempProject project = CreateProject(level);
			await DeployAsync(project);

			// a row before the change of the user, which has no right to insert.
			_ = project.AddFile("Migrations/002.migration.sql", $"insert into dbo.T ( Id ) values ( 2 );\ngo\n{sql}");
			MigrationDeploymentException ex = await Assert.ThrowsAsync<MigrationDeploymentException>(() => DeployAsync(project));

			DbLiveUserNotRevertedException inner = Assert.IsType<DbLiveUserNotRevertedException>(ex.InnerException);
			Assert.StartsWith(Start, inner.Message);
			Assert.Contains(whatStays, inner.Message);
			Assert.Equal(level == "None" ? ["2"] : [], await ListWithoutPoolAsync("select Id from dbo.T"));
			Assert.Empty(await ListWithoutPoolAsync("select version from dblive.migration where status = 'applied' and version = 2"));

			// the sessions of the pool are fit for the next deployment.
			_ = await ListWithoutPoolAsync("delete dbo.T; select 1");
			_ = project.AddFile("Migrations/002.migration.sql", "insert into dbo.T ( Id ) values ( 2 );");
			await DeployAsync(project);
			Assert.Equal(["2"], await ListWithoutPoolAsync("select Id from dbo.T"));

			// for the next one the database is as before.
			_ = await ListWithoutPoolAsync("delete dbo.T; delete dblive.migration where version = 2; select 1");
			Output.WriteLine($"{name}: ok");
		}
	}

	[Theory]
	[InlineData("Migration")]
	[InlineData("Deployment")]
	public async Task Code_file_fails_and_is_not_retried(string level)
	{
		using TempProject project = CreateProject(level)
			.AddFile("Code/a.sql", "create or alter view dbo.v1 as select 1 as x;\ngo\nexecute as user = 'U1';");

		CodeDeploymentAggregateException ex = await Assert.ThrowsAsync<CodeDeploymentAggregateException>(() => DeployAsync(project));

		CodeDeploymentException codeEx = Assert.IsType<CodeDeploymentException>(Assert.Single(ex.InnerExceptions));
		Assert.Contains("The file did not go back to its user, so it is not retried.", codeEx.Message);
		_ = Assert.IsType<DbLiveUserNotRevertedException>(codeEx.InnerException);
		Assert.Empty(await ListWithoutPoolAsync("select name from sys.views where name = 'v1'"));
	}

	[Theory]
	[InlineData("Migration")]
	[InlineData("Deployment")]
	public async Task Code_file_whose_error_skipped_the_revert_is_retried(string level)
	{
		// the first round fails: dbo.z is deployed after it. In the deployment transaction the retry gets the same session.
		using TempProject project = CreateProject(level)
			.AddFile("Code/a.sql", "execute as user = 'U1'; select x from dbo.z; revert;")
			.AddFile("Code/z.sql", "create or alter view dbo.z as select 1 as x;");

		await DeployAsync(project);

		Assert.Equal(
			["code/a.sql", "code/z.sql"],
			await ListWithoutPoolAsync("select relative_path from dblive.code where status = 'applied' and relative_path in ( 'code/a.sql', 'code/z.sql' ) order by relative_path")
		);
	}

	/// <summary>Runs each test, then a test that does nothing, which gets the session of the first one, and must pass.</summary>
	private async Task<Dictionary<string, TestRunResult>> RunEachBeforeAnotherAsync(Dictionary<string, string> tests)
	{
		using TempProject project = CreateProject().AddFile("Tests/next.sql", NoError);
		foreach ((string name, string sql) in tests)
		{
			_ = project.AddFile($"Tests/{name}.sql", sql);
		}

		DbLiveBuilder builder = CreateBuilder(project);
		await builder.CreateDeployer().DeployAsync(DeployParameters.Default);
		IDbLiveTester tester = builder.CreateTester();

		Dictionary<string, TestRunResult> results = [];
		foreach (string name in tests.Keys)
		{
			results[name] = await tester.RunTestAsync(Output.WriteLine, $"Tests/{name}.sql");
			TestRunResult next = await tester.RunTestAsync(Output.WriteLine, "Tests/next.sql");
			Assert.True(next.IsSuccess, $"after {name}: {next.ErrorMessage}");
		}

		return results;
	}

	private async Task DeployAsync(TempProject project) =>
		await CreateBuilder(project).CreateDeployer().DeployAsync(DeployParameters.Default);

	private static TempProject CreateProject(string level = "Migration") => new TempProject()
		.AddFile("settings.json", $$"""{ "TransactionWrapLevel": "{{level}}" }""")
		.AddFile("Migrations/001.migration.sql", Users)
		.AddFile("Code/Works.sql", "create or alter proc dbo.Works as declare @x int = 1;")
		.AddFile("Code/Fails.sql", "create or alter proc dbo.Fails as throw 50001, 'boom', 1;")
		.AddFile("Code/RollsBack.sql", """
			create or alter proc dbo.RollsBack as
			begin try
				throw 50001, 'boom', 1;
			end try
			begin catch
				if @@trancount > 0 rollback;
				throw;
			end catch
			""")
		.AddFile("Code/LeavesUser.sql", "create or alter proc dbo.LeavesUser as execute as user = 'U1';")
		.AddFile("Code/RunsAsUser.sql", "create or alter proc dbo.RunsAsUser with execute as 'U1' as declare @x int = 1;");

	// a session of its own: one of the pool can be the one that the script left.
	private async Task<List<string>> ListWithoutPoolAsync(string sql)
	{
		await using SqlConnection cnn = new(new SqlConnectionStringBuilder(DbCnnString) { Pooling = false }.ConnectionString);
		await cnn.OpenAsync();
		await using SqlCommand cmd = cnn.CreateCommand();
		cmd.CommandText = sql;
		await using SqlDataReader reader = await cmd.ExecuteReaderAsync();
		List<string> rows = [];
		while (await reader.ReadAsync()) rows.Add(Convert.ToString(reader.GetValue(0))!);
		return rows;
	}
}
