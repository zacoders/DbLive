using DbLive.Testing;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace DbLive.MSSQL.Tests;

/// <summary>
/// The SQL tests without a test framework on SQL Server: the test database of a test class (<see cref="DbLiveTestDatabase"/>) and the
/// deployment test (<see cref="DbLiveDeploymentTest"/>) deploy a new database and drop it, also after a failed deployment.
/// </summary>
[SuppressMessage("Usage", "xUnit1041:Fixture arguments to test classes must have fixture sources", Justification = "AssemblyFixture will be properly supported in xUnit v3. waiting.")]
public class TestDatabaseTests(SqlServerIntegrationFixture fixture, ITestOutputHelper output)
	: SqlServerDbTests(fixture, output, createDb: false)
{
	[Fact]
	public async Task Test_database_is_deployed_runs_a_test_and_is_dropped_on_dispose()
	{
		using TempProject project = CreateProject();

		DbLiveTestDatabase database = await DbLiveTestDatabase.DeployAsync(new FixtureBuilder(CreateBuilder(project)), dropDatabaseOnDispose: true);

		Assert.True(await DbExistsAsync());
		TestRunResult result = await database.Tester.RunTestAsync(Output.WriteLine, "Tests/no-person.sql");
		Assert.True(result.IsSuccess, result.ErrorMessage);

		await database.DisposeAsync();

		Assert.False(await DbExistsAsync());
	}

	[Fact]
	public async Task Test_database_without_drop_stays_after_dispose()
	{
		using TempProject project = CreateProject();

		DbLiveTestDatabase database = await DbLiveTestDatabase.DeployAsync(new FixtureBuilder(CreateBuilder(project)), dropDatabaseOnDispose: false);
		await database.DisposeAsync();

		// the drop of the test class removes it.
		Assert.True(await DbExistsAsync());
	}

	[Fact]
	public async Task Failed_deployment_of_the_test_database_drops_it()
	{
		using TempProject project = CreateProject()
			.AddFile("Migrations/002.migration.sql", "select 1/0;");

		_ = await Assert.ThrowsAsync<MigrationDeploymentException>(
			() => DbLiveTestDatabase.DeployAsync(new FixtureBuilder(CreateBuilder(project)), dropDatabaseOnDispose: true)
		);

		Assert.False(await DbExistsAsync());
	}

	[Fact]
	public async Task Deployment_test_writes_the_log_to_the_delegate_and_drops_the_database()
	{
		using TempProject project = CreateProject();
		List<string> lines = [];

		await DbLiveDeploymentTest.RunAsync(new FixtureBuilder(CreateBuilder(project)), lines.Add, dropDatabaseOnComplete: true);

		lines.ForEach(Output.WriteLine);
		// the SQL tests run after the release and after the breaking phase.
		Assert.Equal(2, lines.Count(line => line.EndsWith("] PASSED: Tests/no-person.sql", StringComparison.Ordinal)));
		Assert.False(await DbExistsAsync());
	}

	[Fact]
	public async Task Failed_deployment_test_drops_the_database()
	{
		using TempProject project = CreateProject()
			.AddFile("Migrations/002.migration.sql", "select 1/0;");

		_ = await Assert.ThrowsAsync<MigrationDeploymentException>(
			() => DbLiveDeploymentTest.RunAsync(new FixtureBuilder(CreateBuilder(project)), Output.WriteLine, dropDatabaseOnComplete: true)
		);

		Assert.False(await DbExistsAsync());
	}

	private static TempProject CreateProject() => new TempProject()
		.AddFile("Migrations/001.migration.sql", "create table dbo.Person (Id int not null);")
		.AddFile("Tests/no-person.sql", "select Id from dbo.Person; select 'empty' as assert;");

	/// <summary>The database of the test class, so that it can check that the database exists.</summary>
	private sealed class FixtureBuilder(DbLiveBuilder builder) : IDbLiveFixtureBuilder
	{
		public Task<DbLiveBuilder> GetBuilderAsync() => Task.FromResult(builder);

		public Assembly GetProjectAssembly() => typeof(FixtureBuilder).Assembly;
	}
}
