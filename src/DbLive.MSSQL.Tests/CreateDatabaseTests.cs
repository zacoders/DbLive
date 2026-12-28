using Microsoft.Data.SqlClient;

namespace DbLive.MSSQL.Tests;


/// <summary>
/// <c>CreateDbIfNotExists</c> for a database that exists: the deployment opens the database itself and asks <c>master</c> only when it
/// cannot, so it needs nothing in <c>master</c>. The user of the database alone is the usual one on Azure SQL.
/// </summary>
public class CreateDatabaseTests(SqlServerIntegrationFixture fixture, ITestOutputHelper output)
	: SqlServerDbTests(fixture, output, createDb: false)
{
	private const string Password = "Create-db-1234";

	private static readonly DeployParameters _createDb = DeployParameters.Default with { CreateDbIfNotExists = true };

	[Fact]
	public async Task User_of_the_database_without_access_to_master_deploys()
	{
		await ExecuteAsync(Fixture.MasterDbConnectionString, $"""
			exec sys.sp_configure 'contained database authentication', 1;
			reconfigure;
			create database [{DbName}] containment = partial;
			""");
		await ExecuteAsync(DbCnnString, $"""
			create user [contained-user] with password = '{Password}';
			alter role db_owner add member [contained-user];
			""");

		string userCnnString = UserCnnString("contained-user");

		SqlException ex = await Assert.ThrowsAsync<SqlException>(
			() => ExecuteAsync(userCnnString.SetMsSqlDatabaseName("master"), "select 1;")
		);
		Assert.Equal(18456, ex.Number); // Login failed for user

		await AssertDeploysAsync(userCnnString);
	}

	[Fact]
	public async Task Login_that_does_not_see_the_database_in_master_deploys()
	{
		string login = $"dblive-sees-no-database-{Guid.NewGuid():N}";

		await ExecuteAsync(Fixture.MasterDbConnectionString, $"""
			create database [{DbName}];
			create login [{login}] with password = '{Password}', check_policy = off;
			deny view any database to [{login}];
			""");

		try
		{
			await ExecuteAsync(DbCnnString, $"create user [{login}]; alter role db_owner add member [{login}];");

			await AssertDeploysAsync(UserCnnString(login));
		}
		finally
		{
			await DropLoginAsync(login);
		}
	}

	[Fact]
	public async Task Connection_string_without_a_database_does_not_deploy_to_the_default_database_of_the_login()
	{
		SqlConnectionStringBuilder noDatabase = new(DbCnnString);
		_ = noDatabase.Remove("Initial Catalog");

		using TempProject project = CreateProject();

		_ = await Assert.ThrowsAsync<SqlException>(
			() => CreateBuilder(project).SetDbConnection(noDatabase.ConnectionString).CreateDeployer().DeployAsync(_createDb)
		);

		// master is the default database of the login.
		Assert.False(await HasTableAsync(Fixture.MasterDbConnectionString.SetMsSqlDatabaseName("master")));
	}

	private async Task AssertDeploysAsync(string cnnString)
	{
		using TempProject project = CreateProject();

		await using DbLiveBuilder builder = CreateBuilder(project).SetDbConnection(cnnString);
		await builder.CreateDeployer().DeployAsync(_createDb);

		Assert.True(await HasTableAsync(DbCnnString));
	}

	private static TempProject CreateProject() => new TempProject()
		.AddFile("Migrations/001.migration.sql", "create table dbo.create_database_test ( id int not null );");

	private string UserCnnString(string user) =>
		new SqlConnectionStringBuilder(DbCnnString) { UserID = user, Password = Password }.ConnectionString;

	private static async Task<bool> HasTableAsync(string cnnString)
	{
		await using SqlConnection cnn = new(cnnString);
		await cnn.OpenAsync();
		await using SqlCommand cmd = new("select count(*) from sys.tables where name = 'create_database_test'", cnn);
		return (int)(await cmd.ExecuteScalarAsync())! == 1;
	}

	private static async Task ExecuteAsync(string cnnString, string sql)
	{
		await using SqlConnection cnn = new(cnnString);
		await cnn.OpenAsync();
		await using SqlCommand cmd = new(sql, cnn);
		_ = await cmd.ExecuteNonQueryAsync();
	}
}
