namespace DbLive.Tool.Tests;

/// <summary>
/// The commands on a server, the same tests for each database engine: the exit code, the output, and no test database left behind.
/// The tests of a class run one after another, and each engine has one class with a server of its own, so a test database that is there
/// after a run is of that run.
/// </summary>
public abstract class CommandLineToolDbTests : IDisposable
{
	private const string DropsOldName = "Migrations/002.breaking.sql";

	private readonly TempProject _project = new TempProject()
		.AddFile("settings.json", """{ "ProjectId": "console-tests" }""")
		.AddFile("Migrations/001.tables.sql", "create table person (id int not null, old_name varchar(50) null);")
		.AddFile("Migrations/002.ids.sql", "update person set id = id + 10;")
		.AddFile("Migrations/002.setup.test.sql", "insert into person (id, old_name) values (1, 'a');")
		.AddFile("Migrations/002.ids-are-moved.test.sql", "select id from person; select 'rows' as assert; select 11 as id;")
		.AddFile(DropsOldName, "alter table person drop column old_name;")
		.AddFile("Tests/no-person.sql", "select id from person; select 'empty' as assert;");

	/// <summary>The database that the connection string of the tool names. It does not exist before the test.</summary>
	protected string DbName { get; } = $"console-{Guid.NewGuid()}";

	private protected abstract string Provider { get; }

	/// <summary>The connection string of the server, with <see cref="DbName"/>.</summary>
	private protected abstract string ConnectionString { get; }

	/// <summary>The connection string of the server, without the name of a database.</summary>
	private protected abstract string WithoutDatabase { get; }

	private protected abstract string Password { get; }

	/// <summary>A server that does not answer.</summary>
	private protected abstract string UnreachableServer { get; }

	private protected abstract string WithPassword(string password);

	private protected abstract Task<string[]> GetDatabasesAsync();

	/// <summary>The columns of the table <c>person</c> in <see cref="DbName"/>, in their order.</summary>
	private protected abstract Task<string[]> GetPersonColumnsAsync();

	private protected Task<ToolRun> RunWithConnectionAsync(string connectionString, params string[] args) =>
		ToolRun.RunAsync(_project.Path, connectionString, [.. args, "--provider", Provider]);

	private Task<ToolRun> RunAsync(params string[] args) => RunWithConnectionAsync(ConnectionString, args);

	public void Dispose()
	{
		_project.Dispose();
		GC.SuppressFinalize(this);
	}

	[Fact]
	public async Task Deploy_then_breaking_phase()
	{
		ToolRun withoutDatabase = await RunAsync("deploy");
		Assert.Equal(1, withoutDatabase.ExitCode);
		Assert.Contains("The deployment failed.", withoutDatabase.Error);
		Assert.Contains(DbName, withoutDatabase.Error);
		Assert.Contains("deploy --create-db", withoutDatabase.Error);
		Assert.DoesNotContain(DbName, await GetDatabasesAsync());

		ToolRun created = await RunAsync("deploy", "--create-db");
		Assert.Equal(0, created.ExitCode);
		Assert.Contains("Migrations/001.tables.sql", created.Output);
		Assert.Empty(created.Error);
		Assert.Equal(["id", "old_name"], await GetPersonColumnsAsync());

		ToolRun again = await RunAsync("deploy");
		Assert.Equal(0, again.ExitCode);
		Assert.Equal(["id", "old_name"], await GetPersonColumnsAsync());

		ToolRun breaking = await RunAsync("deploy", "--breaking");
		Assert.Equal(0, breaking.ExitCode);
		Assert.Contains(DropsOldName, breaking.Output);
		Assert.Equal(["id"], await GetPersonColumnsAsync());
	}

	[Fact]
	public async Task Breaking_phase_before_the_release_exits_with_1_and_names_the_command()
	{
		Assert.Equal(0, (await RunAsync("deploy", "--create-db")).ExitCode);
		_ = _project.AddFile("Code/new-code.sql", "select 1;");

		ToolRun run = await RunAsync("deploy", "--breaking");

		Assert.Equal(1, run.ExitCode);
		Assert.Contains("With this tool: first deploy, then deploy --breaking", run.Error);
		Assert.Equal(["id", "old_name"], await GetPersonColumnsAsync());
	}

	[Fact]
	public async Task Repair_checksums_accepts_an_edited_migration()
	{
		Assert.Equal(0, (await RunAsync("deploy", "--create-db")).ExitCode);
		_ = _project.AddFile("Migrations/001.tables.sql", "create table person (id int not null, old_name varchar(50) null); -- edited");

		ToolRun edited = await RunAsync("deploy");
		Assert.Equal(1, edited.ExitCode);
		Assert.Contains("001.tables.sql", edited.Error);
		Assert.Contains("deploy --repair-checksums", edited.Error);

		Assert.Equal(0, (await RunAsync("deploy", "--repair-checksums")).ExitCode);
		Assert.Equal(0, (await RunAsync("deploy")).ExitCode);
	}

	[Fact]
	public async Task Failed_deployment_exits_with_1_and_shows_the_error_of_the_server_without_a_stack_trace()
	{
		_ = _project.AddFile("Migrations/003.wrong.sql", "insert into missing_table (id) values (1);");

		ToolRun run = await RunAsync("deploy", "--create-db");

		Assert.Equal(1, run.ExitCode);
		Assert.Contains("Migrations/003.wrong.sql", run.Error);
		Assert.Contains("missing_table", run.Error);
		Assert.DoesNotContain("   at ", run.Error);
	}

	[Fact]
	public async Task Test_runs_the_sql_tests_and_the_deployment_test_and_drops_its_databases()
	{
		ToolRun run = await RunAsync("test");

		Assert.Equal(0, run.ExitCode);
		Assert.Equal(
			[
				"Deploying the project to a new test database.",
				"PASSED: Tests/no-person.sql",
				"PASSED: Migrations/002.ids-are-moved.test.sql",
				"Running the deployment test: the release, the breaking phase, the breaking phase again.",
				"PASSED: The deployment test",
				"",
				"SQL tests: 2 passed, 0 failed. The deployment test: passed.",
				""
			],
			run.Lines
		);
		await AssertNoDatabaseIsLeftAsync();
	}

	[Fact]
	public async Task Test_needs_no_database_name()
	{
		ToolRun run = await RunWithConnectionAsync(WithoutDatabase, "test");

		Assert.Equal(0, run.ExitCode);
		await AssertNoDatabaseIsLeftAsync();
	}

	[Fact]
	public async Task Failed_sql_tests_exit_with_1_and_show_the_reason_once()
	{
		_ = _project
			.AddFile("Tests/wrong.sql", "select id from person; select 'has-rows' as assert;")
			.AddFile("Migrations/002.wrong.test.sql", "select id from person; select 'empty' as assert;");

		ToolRun run = await RunAsync("test");

		Assert.Equal(1, run.ExitCode);
		Assert.Contains("PASSED: Tests/no-person.sql", run.Lines);
		Assert.Contains("FAILED: Tests/wrong.sql", run.Lines);
		Assert.Contains("FAILED: Migrations/002.wrong.test.sql", run.Lines);
		Assert.Contains("FAILED: The deployment test", run.Lines);
		Assert.Contains("SQL tests: 2 passed, 2 failed. The deployment test: failed.", run.Lines);
		// the deployment test runs the same tests and fails with them: its log is not shown.
		Assert.Contains("  Unit test run failed. Failed test count 1 of 2: 'Tests/wrong.sql'. Correct them first: why they failed is above.", run.Lines);
		Assert.DoesNotContain("Starting deployment.", run.Output);
		await AssertNoDatabaseIsLeftAsync();
	}

	[Fact]
	public async Task Failed_deployment_to_the_test_database_skips_the_deployment_test()
	{
		_ = _project.AddFile("Migrations/003.wrong.sql", "insert into missing_table (id) values (1);");

		ToolRun run = await RunAsync("test");

		Assert.Equal(1, run.ExitCode);
		Assert.Contains("FAILED: The deployment to the test database", run.Lines);
		Assert.Contains("missing_table", run.Output);
		Assert.DoesNotContain("Running the deployment test", run.Output);
		await AssertNoDatabaseIsLeftAsync();
	}

	[Fact]
	public async Task Failed_deployment_test_shows_its_log()
	{
		// the first breaking deployment drops the table, the second one fails: the SQL tests deploy once and pass.
		_ = _project
			.AddFile("Migrations/003.temporary.sql", "create table temporary_table (id int not null);")
			.AddFile("Code/temporary.breaking.sql", "drop table temporary_table;");

		ToolRun run = await RunAsync("test");

		Assert.Equal(1, run.ExitCode);
		Assert.Contains("SQL tests: 2 passed, 0 failed. The deployment test: failed.", run.Lines);
		Assert.Contains("Starting deployment.", run.Output);
		Assert.Contains("Code/temporary.breaking.sql", run.Output);
		// every line of the reason is indented.
		Assert.Equal(["FAILED: The deployment test"], run.Lines.Where(line => line.StartsWith("FAILED", StringComparison.Ordinal)));
		await AssertNoDatabaseIsLeftAsync();
	}

	[Fact]
	public async Task Project_error_fails_the_test_run()
	{
		_ = _project.AddFile("settings.json", """{ "NoSuchSetting": 1 }""");

		ToolRun run = await RunAsync("test");

		Assert.Equal(1, run.ExitCode);
		Assert.Contains("NoSuchSetting", run.Output);
		await AssertNoDatabaseIsLeftAsync();
	}

	[Theory]
	[InlineData("deploy")]
	[InlineData("test")]
	public async Task Password_is_not_in_the_output_when_the_connection_fails(string command)
	{
		const string wrongPassword = "Wrong-Secret-1";

		ToolRun refused = await RunWithConnectionAsync(WithPassword(wrongPassword), command);
		Assert.Equal(1, refused.ExitCode);
		Assert.DoesNotContain(wrongPassword, refused.All);

		ToolRun unreachable = await RunWithConnectionAsync(UnreachableServer, command);
		Assert.Equal(1, unreachable.ExitCode);
		Assert.DoesNotContain(Password, unreachable.All);
	}

	private async Task AssertNoDatabaseIsLeftAsync()
	{
		string[] databases = await GetDatabasesAsync();

		Assert.DoesNotContain(databases, name => name.StartsWith("dblive--", StringComparison.OrdinalIgnoreCase));
		Assert.DoesNotContain(DbName, databases);
	}
}
