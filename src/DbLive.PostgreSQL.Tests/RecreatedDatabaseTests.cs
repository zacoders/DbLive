using Npgsql;

namespace DbLive.PostgreSQL.Tests;

/// <summary>
/// A test database with a fixed name, dropped by the SQL of the user and deployed again in the same process: the recipe for tests without
/// xUnit in the docs of DbLive 2.0.0. The user clears the pool of the connection string after the drop, which ended its sessions. So
/// DbLive connects with the connection string as it is: in a pool of its own the next deployment got a dead session, <c>57P01</c> (0099-24).
/// </summary>
public class RecreatedDatabaseTests(PostgreSqlFixture fixture, ITestOutputHelper output)
	: PostgreSqlDbTests(fixture, output, createDb: false)
{
	private static readonly DeployParameters CreateDb = DeployParameters.Default with { CreateDbIfNotExists = true };

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Database_that_the_user_dropped_is_deployed_and_tested_again(bool oneBuilderForAllRuns)
	{
		using TempProject project = CreateProject();
		await using DbLiveBuilder sharedBuilder = CreateBuilder(project);

		for (int run = 1; run <= 3; run++)
		{
			await DropDatabaseAsync();

			await using DbLiveBuilder newBuilder = CreateBuilder(project);
			DbLiveBuilder builder = oneBuilderForAllRuns ? sharedBuilder : newBuilder;

			await builder.CreateDeployer().DeployAsync(CreateDb);
			await builder.CreateTester().RunAllTestsAsync();
		}
	}

	[Fact]
	public async Task Tests_on_a_database_that_the_user_dropped_fail_with_its_name()
	{
		using TempProject project = CreateProject();
		await using DbLiveBuilder builder = CreateBuilder(project);
		await builder.CreateDeployer().DeployAsync(CreateDb);

		await DropDatabaseAsync();

		DatabaseNotFoundException ex = await Assert.ThrowsAsync<DatabaseNotFoundException>(builder.CreateTester().RunAllTestsAsync);
		Assert.Equal(DbName, ex.DatabaseName);
	}

	private static TempProject CreateProject() => new TempProject()
		.AddFile("Migrations/001.migration.sql", "create table t1 ( id int not null );")
		.AddFile("Code/v1.sql", "create or replace view v1 as select id from t1;")
		.AddFile("Tests/v1.test.sql", "select id from v1; select 'empty' as assert;");

	// as the recipe does it, with the SQL and the pool of the user.
	private async Task DropDatabaseAsync()
	{
		await using NpgsqlConnection cnn = new(DbCnnString.SetPostgreSqlDatabaseName("postgres"));
		await cnn.OpenAsync();
		await using NpgsqlCommand drop = new($"drop database if exists \"{DbName}\" with (force);", cnn);
		_ = await drop.ExecuteNonQueryAsync();

		NpgsqlConnection.ClearPool(new NpgsqlConnection(DbCnnString));
	}
}
