namespace DbLive.Tool.Tests;

/// <summary>
/// What the tool does before it connects: the arguments, the connection string and the scripts folder.
/// </summary>
public sealed class CommandLineToolTests : IDisposable
{
	private const string ConnectionString = "Host=localhost;Database=db";

	private readonly TempProject _project = new TempProject().AddFile("Migrations/001.migration.sql", "select 1;");

	public void Dispose() => _project.Dispose();

	[Theory]
	[InlineData("Required command was not provided.")]
	[InlineData("Unrecognized command or argument 'migrate'.", "migrate")]
	[InlineData("Option '--provider' is required.", "deploy")]
	[InlineData("Option '--provider' is required.", "test")]
	[InlineData("Argument 'mysql' not recognized.", "deploy", "--provider", "mysql")]
	[InlineData("Unrecognized command or argument '--braking'.", "deploy", "--provider", "postgresql", "--braking")]
	[InlineData("Unrecognized command or argument '--breaking'.", "test", "--provider", "postgresql", "--breaking")]
	[InlineData("--create-db belongs to the deployment of the release", "deploy", "--provider", "postgresql", "--breaking", "--create-db")]
	[InlineData("--repair-checksums belongs to the deployment of the release", "deploy", "--provider", "postgresql", "--breaking", "--repair-checksums")]
	public async Task Wrong_arguments_exit_with_2_and_say_what_is_wrong(string message, params string[] args)
	{
		ToolRun run = await ToolRun.RunAsync(_project.Path, ConnectionString, args);

		Assert.Equal(2, run.ExitCode);
		Assert.Contains(message, run.Error);
		Assert.Contains("--help", run.Error);
		Assert.Empty(run.Output);
	}

	[Theory]
	[InlineData("--help")]
	[InlineData("deploy", "--help")]
	[InlineData("test", "--help")]
	[InlineData("--version")]
	public async Task Help_and_version_exit_with_0_without_a_connection_string(params string[] args)
	{
		ToolRun run = await ToolRun.RunAsync(_project.Path, connectionString: null, args);

		Assert.Equal(0, run.ExitCode);
		Assert.NotEmpty(run.Output);
		Assert.Empty(run.Error);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData(" \n")]
	public async Task No_connection_string_exits_with_2(string? connectionString)
	{
		ToolRun run = await ToolRun.RunAsync(_project.Path, connectionString, "deploy", "--provider", "postgresql");

		Assert.Equal(2, run.ExitCode);
		Assert.Contains("DBLIVE_CONNECTION is not set", run.Error);
	}

	[Theory]
	// the rest of a password with ; that is not in quotes is a key for the providers, and their errors name the key.
	[InlineData("postgresql", "Host=h;Password=begin;secret;Port=5432")]
	[InlineData("postgresql", "Host=h;Password=begin;secret=1;Port=5432")]
	[InlineData("postgresql", "Host=h;Password=secret;Port=abc")]
	[InlineData("postgresql", "secret")]
	[InlineData("mssql", "Server=h;Password=begin;secret;Encrypt=True")]
	[InlineData("mssql", "Server=h;Password=begin;secret=1")]
	[InlineData("mssql", "Server=h;Password=secret;Connect Timeout=abc")]
	[InlineData("mssql", "mssql+pyodbc://user:secret@host/db")]
	// 1054: SqlClient knows these keys and does not support them, and the number is too large. Not an ArgumentException, as for the others.
	[InlineData("mssql", "Server=h;Password=secret;Network Library=dbmssocn")]
	[InlineData("mssql", "Server=h;Password=secret;Connection Reset=true")]
	[InlineData("mssql", "Server=h;Password=secret;Context Connection=true")]
	[InlineData("mssql", "Server=h;Password=secret;Connect Timeout=99999999999")]
	public async Task Invalid_connection_string_exits_with_2_and_does_not_show_the_password(string provider, string connectionString)
	{
		ToolRun run = await ToolRun.RunAsync(_project.Path, connectionString, "deploy", "--provider", provider);

		Assert.Equal(2, run.ExitCode);
		Assert.Contains("DBLIVE_CONNECTION is not a valid connection string", run.Error);
		Assert.DoesNotContain("secret", run.All, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>The code 2 and not 1 shows that the tool did not connect: there is no server.</summary>
	[Theory]
	[InlineData("mssql", "Server=127.0.0.1,1;User ID=sa;Password=secret;Connect Timeout=1")]
	[InlineData("mssql", "Server=127.0.0.1,1;Database=;User ID=sa;Password=secret;Connect Timeout=1")]
	[InlineData("postgresql", "Host=127.0.0.1;Port=1;Username=postgres;Password=secret")]
	[InlineData("postgresql", "Host=127.0.0.1;Port=1;Database=;Username=postgres;Password=secret")]
	[InlineData("postgresql", "postgresql://postgres:secret@127.0.0.1:1")]
	[InlineData("postgresql", "postgresql://postgres:secret@127.0.0.1:1/?sslmode=disable")]
	public async Task Deploy_without_a_database_name_exits_with_2(string provider, string connectionString)
	{
		foreach (string[] option in new string[][] { [], ["--breaking"], ["--create-db"] })
		{
			ToolRun run = await ToolRun.RunAsync(_project.Path, connectionString, ["deploy", "--provider", provider, .. option]);

			Assert.Equal(2, run.ExitCode);
			Assert.Contains("DBLIVE_CONNECTION does not name the database", run.Error);
			Assert.DoesNotContain("   at ", run.Error);
			Assert.DoesNotContain("secret", run.All);
			Assert.Empty(run.Output);
		}
	}

	/// <summary>DbLive checks these settings before it connects, so the test needs no server.</summary>
	[Theory]
	[InlineData("postgresql", "Host=localhost;Database=db;Enlist=False", "Enlist")]
	[InlineData("mssql", "Server=localhost;Database=db;Pooling=False", "Pooling")]
	public async Task Unsupported_setting_of_the_connection_string_exits_with_1_without_a_stack_trace(string provider, string connectionString, string setting)
	{
		ToolRun run = await ToolRun.RunAsync(_project.Path, connectionString, "deploy", "--provider", provider);

		Assert.Equal(1, run.ExitCode);
		Assert.Contains(setting, run.Error);
		Assert.DoesNotContain("   at ", run.Error);
	}

	/// <summary>
	/// 1054: what a file without the permission to read it does in the container. A file open without sharing fails on Windows and on Linux.
	/// </summary>
	[Theory]
	[InlineData("deploy")]
	[InlineData("test")]
	public async Task Script_that_cannot_be_read_exits_with_1_without_a_stack_trace(string command)
	{
		string script = Path.Combine(_project.Path, "Migrations", "001.migration.sql");
		using FileStream locked = new(script, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

		ToolRun run = await ToolRun.RunAsync(_project.Path, ConnectionString, command, "--provider", "postgresql");

		Assert.Equal(1, run.ExitCode);
		Assert.Contains("001.migration.sql", run.All);
		Assert.DoesNotContain("   at ", run.All);
	}

	[Theory]
	[InlineData("deploy")]
	[InlineData("test")]
	public async Task Missing_or_empty_scripts_folder_exits_with_2(string command)
	{
		string missing = Path.Combine(_project.Path, "missing");
		// what Docker mounts for a path that does not exist.
		string empty = Directory.CreateDirectory(Path.Combine(_project.Path, "empty")).FullName;

		foreach (string scriptsPath in new[] { missing, empty })
		{
			ToolRun run = await ToolRun.RunAsync(scriptsPath, ConnectionString, command, "--provider", "postgresql");

			Assert.Equal(2, run.ExitCode);
			Assert.Contains($"No scripts in {scriptsPath}.", run.Error);
		}
	}
}
