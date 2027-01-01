using DbLive.Testing;
using Microsoft.Data.SqlClient;
using System.Data;
using System.Reflection;

namespace DbLive.MSSQL.Tests;

/// <summary>
/// The SQL tests without a test framework on SQL Server: the test database of a test class (<see cref="DbLiveTestDatabase"/>) and the
/// deployment test (<see cref="DbLiveDeploymentTest"/>) deploy a new database and drop it, also after a failed deployment.
/// </summary>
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

	/// <summary>
	/// A C# test shares the pool of the deployment: SQL Server keeps the isolation level of a pooled connection, so the test starts at
	/// the <c>TransactionIsolationLevel</c> of the project, as the docs say. 2: read committed, the default; 4: serializable.
	/// </summary>
	[Theory]
	[InlineData("{}", 2)]
	[InlineData("""{ "TransactionIsolationLevel": "Serializable" }""", 4)]
	public async Task Connection_string_connects_to_the_test_database_at_the_isolation_level_of_the_deployment(string settings, int expectedLevel)
	{
		using TempProject project = CreateProject().AddFile("settings.json", settings);
		await using DbLiveTestDatabase database = await DbLiveTestDatabase.DeployAsync(new FixtureBuilder(CreateBuilder(project)), dropDatabaseOnDispose: true);

		await using SqlConnection cnn = new(database.ConnectionString);
		await cnn.OpenAsync();
		await using SqlCommand cmd = new(
			"select concat(db_name(), ':', transaction_isolation_level) from sys.dm_exec_sessions where session_id = @@spid and object_id('dbo.Person') is not null", cnn);

		Assert.Equal($"{DbName}:{expectedLevel}", await cmd.ExecuteScalarAsync());
	}

	/// <summary>The example of a test with two sessions in docs/unit-testing/index.md ("C# tests on the test database").</summary>
	[Fact]
	public async Task Two_sessions_of_a_test_take_different_jobs_from_a_queue()
	{
		using TempProject project = new TempProject()
			.AddFile("Migrations/001.migration.sql", """
				create table dbo.Job
				(
				    JobId int identity constraint PK_Job primary key
				  , Name varchar(50) not null
				  , TakenUtc datetime2 null
				);
				""")
			.AddFile("Code/dbo.TakeJob.sql", """
				create or alter proc dbo.TakeJob
				as
				    set nocount on;

				    update top (1) dbo.Job with (rowlock, updlock, readpast)
				    set TakenUtc = sysutcdatetime()
				    output inserted.JobId
				    where TakenUtc is null;
				""");
		await using DbLiveTestDatabase database = await DbLiveTestDatabase.DeployAsync(new FixtureBuilder(CreateBuilder(project)), dropDatabaseOnDispose: true);

		await using SqlConnection worker1 = new(database.ConnectionString);
		await using SqlConnection worker2 = new(database.ConnectionString);
		await worker1.OpenAsync();
		await worker2.OpenAsync();

		await using SqlCommand addJobs = new("insert into dbo.Job (Name) values ('first'), ('second');", worker1);
		_ = await addJobs.ExecuteNonQueryAsync();

		// the first worker still works on its job: its transaction stays open until the end of the test.
		await using SqlTransaction transaction = (SqlTransaction)await worker1.BeginTransactionAsync();
		await using SqlCommand take1 = new("dbo.TakeJob", worker1, transaction) { CommandType = CommandType.StoredProcedure };
		await using SqlCommand take2 = new("dbo.TakeJob", worker2) { CommandType = CommandType.StoredProcedure };

		int job1 = Assert.IsType<int>(await take1.ExecuteScalarAsync());
		int job2 = Assert.IsType<int>(await take2.ExecuteScalarAsync());

		Assert.NotEqual(job1, job2);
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
