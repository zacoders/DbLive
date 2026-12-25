using DbLive.Testing;
using Npgsql;

namespace DbLive.PostgreSQL.Tests;

/// <summary>
/// The error of a script has the <c>DETAIL</c> and the hint of the server, in a deployment and in a failed SQL test. Npgsql redacts the
/// detail by default; DbLive turns it on for its own connections (0099-21).
/// </summary>
public class ErrorDetailTests(PostgreSqlFixture fixture, ITestOutputHelper output)
	: PostgreSqlDbTests(fixture, output)
{
	private const string TableWithView = "create table t1 ( id int primary key ); create view v1 as select id from t1;";

	private const string Dependents = "view v1 depends on table t1";

	[Fact]
	public async Task Failed_migration_names_the_objects_that_depend_on_the_dropped_table()
	{
		string message = await DropTableAsync(DbCnnString);

		Assert.Contains($"DETAIL: {Dependents}", message);
		Assert.Contains("Hint: Use DROP ... CASCADE to drop the dependent objects too.", message);
	}

	[Fact]
	public async Task Connection_string_that_turns_the_detail_off_keeps_it_out_of_the_error()
	{
		string message = await DropTableAsync(DbCnnString + ";Include Error Detail=false");

		Assert.Contains("DETAIL: Detail redacted", message);
		Assert.DoesNotContain(Dependents, message);
	}

	[Fact]
	public async Task Failed_sql_test_has_the_detail_and_the_hint()
	{
		using TempProject project = new TempProject()
			.AddFile("Migrations/001.migration.sql", TableWithView)
			.AddFile("Tests/drop.sql", "drop table t1; select 'no-error' as assert;")
			.AddFile("Tests/arguments.sql", "select abs(1, 2); select 'no-error' as assert;");

		await using DbLiveBuilder builder = CreateBuilder(project);
		await builder.CreateDeployer().DeployAsync(DeployParameters.Default);
		IDbLiveTester tester = builder.CreateTester();

		TestRunResult drop = await tester.RunTestAsync(Output.WriteLine, "Tests/drop.sql");
		Assert.False(drop.IsSuccess);
		Assert.Contains($"DETAIL: {Dependents}", drop.ErrorMessage);
		Assert.Contains("HINT: Use DROP ... CASCADE to drop the dependent objects too.", drop.ErrorMessage);

		// the hint up to PostgreSQL 18, "No function matches the given name and argument types. ..."; the detail on 19, "No function of that
		// name accepts the given number of arguments."
		TestRunResult arguments = await tester.RunTestAsync(Output.WriteLine, "Tests/arguments.sql");
		Assert.False(arguments.IsSuccess);
		Assert.Contains("No function ", arguments.ErrorMessage);
	}

	// Npgsql keeps the types of the database for a connection string from its first connection, and DbLive connects with another string
	// than this connection.
	[Fact]
	public async Task Connection_string_used_before_the_deployment_reads_the_types_that_it_created()
	{
		await using NpgsqlConnection cnn = new(DbCnnString);
		await cnn.OpenAsync();
		await cnn.CloseAsync();

		using TempProject project = new TempProject().AddFile("Migrations/001.migration.sql", "create type mood as enum ( 'happy' );");
		await using DbLiveBuilder builder = CreateBuilder(project);
		await builder.CreateDeployer().DeployAsync(DeployParameters.Default);

		await cnn.OpenAsync();
		await using NpgsqlCommand cmd = new("select 'happy'::mood", cnn);
		Assert.Equal("happy", await cmd.ExecuteScalarAsync());
	}

	private async Task<string> DropTableAsync(string connectionString)
	{
		using TempProject project = new TempProject()
			.AddFile("Migrations/001.migration.sql", TableWithView)
			.AddFile("Migrations/002.migration.sql", "drop table t1;");

		await using DbLiveBuilder builder = CreateBuilder(project).SetDbConnection(connectionString);

		MigrationDeploymentException ex = await Assert.ThrowsAsync<MigrationDeploymentException>(
			() => builder.CreateDeployer().DeployAsync(DeployParameters.Default)
		);
		return ex.Message;
	}
}
