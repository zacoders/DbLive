using DbLive.Adapter;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DbLive.PostgreSQL.Tests;

/// <summary>
/// <c>CreateDbIfNotExists</c> for a database that exists: the deployment opens the database itself and goes to the database
/// <c>postgres</c> only when it does not exist, so the role needs no access to <c>postgres</c>.
/// </summary>
public class CreateDatabaseTests(PostgreSqlFixture fixture, ITestOutputHelper output)
	: PostgreSqlDbTests(fixture, output, createDb: false)
{
	private static readonly DeployParameters _createDb = DeployParameters.Default with { CreateDbIfNotExists = true };

	private readonly string _role = $"dblive-no-postgres-{Guid.NewGuid():N}";

	public override async ValueTask DisposeAsync()
	{
		// the role owns the database, so it is dropped after it.
		await base.DisposeAsync();
		await ExecuteAsync(Fixture.PostgresDBConnectionString, $"drop role if exists \"{_role}\";");
	}

	[Fact]
	public async Task Role_without_access_to_the_database_postgres_deploys()
	{
		const string password = "create-db-1234";

		await ExecuteAsync(Fixture.PostgresDBConnectionString, $"create role \"{_role}\" login password '{password}';");
		await ExecuteAsync(Fixture.PostgresDBConnectionString, $"create database \"{DbName}\" owner \"{_role}\";");

		string roleCnnString = new NpgsqlConnectionStringBuilder(DbCnnString) { Username = _role, Password = password }.ConnectionString;

		// every role may connect to postgres by default. The other tests connect as a superuser, whom the revoke does not reach.
		await ExecuteAsync(Fixture.PostgresDBConnectionString, "revoke connect on database postgres from public;");

		try
		{
			PostgresException ex = await Assert.ThrowsAsync<PostgresException>(
				() => ExecuteAsync(roleCnnString.SetPostgreSqlDatabaseName("postgres"), "select 1;")
			);
			Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);

			using TempProject project = CreateProject();

			await using DbLiveBuilder builder = CreateBuilder(project).SetDbConnection(roleCnnString);
			await builder.CreateDeployer().DeployAsync(_createDb);
		}
		finally
		{
			await ExecuteAsync(Fixture.PostgresDBConnectionString, "grant connect on database postgres to public;");
		}

		Assert.True(await HasTableAsync(DbCnnString));
	}

	[Fact]
	public async Task Dropped_database_is_created_while_the_pool_has_a_session_of_it()
	{
		await using DbLiveBuilder builder = CreateBuilder();
		IDbLiveDA da = builder.GetRequiredService<IDbLiveDA>();

		await da.CreateDBAsync();

		// leaves a session in the pool of the connection string. The drop ends it on the server, and the pool still gives it out as open.
		await ExecuteAsync(DbCnnString, "select 1;");
		await ExecuteAsync(Fixture.PostgresDBConnectionString, $"drop database \"{DbName}\" with (force);");

		await da.CreateDBAsync();

		Assert.True(await DbExistsAsync());
	}

	[Fact]
	public async Task Connection_string_without_a_database_does_not_deploy_to_the_database_named_as_the_user()
	{
		NpgsqlConnectionStringBuilder noDatabase = new(DbCnnString);
		_ = noDatabase.Remove("Database");

		using TempProject project = CreateProject();
		await using DbLiveBuilder builder = CreateBuilder(project).SetDbConnection(noDatabase.ConnectionString);

		_ = await Assert.ThrowsAnyAsync<ArgumentException>(() => builder.CreateDeployer().DeployAsync(_createDb));

		// without a database name Npgsql opens the one named as the user.
		Assert.False(await HasTableAsync(DbCnnString.SetPostgreSqlDatabaseName(noDatabase.Username!)));
	}

	private static TempProject CreateProject() => new TempProject()
		.AddFile("Migrations/001.migration.sql", "create table create_database_test ( id int not null );");

	private static async Task<bool> HasTableAsync(string cnnString)
	{
		await using NpgsqlConnection cnn = new(cnnString);
		await cnn.OpenAsync();
		await using NpgsqlCommand cmd = new("select exists(select 1 from pg_tables where tablename = 'create_database_test')", cnn);
		return (bool)(await cmd.ExecuteScalarAsync())!;
	}

	private static async Task ExecuteAsync(string cnnString, string sql)
	{
		await using NpgsqlConnection cnn = new(cnnString);
		await cnn.OpenAsync();
		await using NpgsqlCommand cmd = new(sql, cnn);
		_ = await cmd.ExecuteNonQueryAsync();
	}
}
