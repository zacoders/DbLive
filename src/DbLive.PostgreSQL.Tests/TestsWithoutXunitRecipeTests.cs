using DbLive.Testing;
using Npgsql;
using System.Reflection;

namespace DbLive.PostgreSQL.Tests;


/// <summary>
/// The recipe for the SQL tests without an xUnit adapter ("SQL tests in another test framework" in docs/unit-testing/index.md,
/// Section 8.2 in docs/llms/running-tests.txt), as it is there, on a server of your own: the deployment test in one test, and every SQL test
/// as a test case on the test database of a test class. The fixture builder of the recipe is wrapped to see the names of its databases.
/// </summary>
public class TestsWithoutXunitRecipeTests(PostgreSqlFixture _fixture, ITestOutputHelper _output)
{
	private static readonly Assembly MyDb = Assembly.Load("Demo.PostgreSQL.Chinook");

	[Fact]
	public async Task Deployment_test_in_one_test()
	{
		DatabaseNames fixtureBuilder = new(new PostgreSqlFixtureBuilder(MyDb, _fixture.PostgresDBConnectionString));

		await DbLiveDeploymentTest.RunAsync(fixtureBuilder, _output.WriteLine, dropDatabaseOnComplete: true);

		Assert.False(await DbExistsAsync(Assert.Single(fixtureBuilder.Names)));
	}

	[Fact]
	public async Task Every_sql_test_as_a_test_case_on_the_database_of_the_test_class()
	{
		DatabaseNames fixtureBuilder = new(new PostgreSqlFixtureBuilder(MyDb, _fixture.PostgresDBConnectionString));
		IReadOnlyList<SqlTestInfo> testCases = DbLiveSqlTests.Get(MyDb);

		// the setup of the test class
		DbLiveTestDatabase database = await DbLiveTestDatabase.DeployAsync(fixtureBuilder, dropDatabaseOnDispose: true);

		Assert.True(await DbExistsAsync(Assert.Single(fixtureBuilder.Names)));

		// a test case
		foreach (SqlTestInfo testCase in testCases)
		{
			TestRunResult result = await database.Tester.RunTestAsync(_output.WriteLine, testCase.RelativePath);
			Assert.True(result.IsSuccess, result.ErrorMessage);
		}

		// the cleanup of the test class
		await database.DisposeAsync();

		// one more database for each test of a migration.
		int migrationTests = testCases.Count(test => test.RelativePath.StartsWith("Migrations/", StringComparison.Ordinal));
		Assert.NotEqual(0, migrationTests);
		Assert.NotEqual(migrationTests, testCases.Count);
		Assert.Equal(1 + migrationTests, fixtureBuilder.Names.Distinct().Count());
		foreach (string name in fixtureBuilder.Names)
		{
			Assert.False(await DbExistsAsync(name));
		}
	}

	private async Task<bool> DbExistsAsync(string name)
	{
		await using NpgsqlConnection cnn = new(_fixture.PostgresDBConnectionString);
		await cnn.OpenAsync();
		await using NpgsqlCommand cmd = new("select exists(select 1 from pg_database where datname = @name)", cnn);
		_ = cmd.Parameters.AddWithValue("name", name);
		return (bool)(await cmd.ExecuteScalarAsync())!;
	}

	private sealed class DatabaseNames(IDbLiveFixtureBuilder fixtureBuilder) : IDbLiveFixtureBuilder
	{
		public List<string> Names { get; } = [];

		public async Task<DbLiveBuilder> GetBuilderAsync()
		{
			DbLiveBuilder builder = await fixtureBuilder.GetBuilderAsync();
			Names.Add(new NpgsqlConnectionStringBuilder(builder.GetRequiredService<IDbLiveDbConnection>().ConnectionString).Database!);
			return builder;
		}

		public Assembly GetProjectAssembly() => fixtureBuilder.GetProjectAssembly();
	}
}
