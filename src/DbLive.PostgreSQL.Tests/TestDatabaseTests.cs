using DbLive.Testing;
using Npgsql;
using System.Reflection;

namespace DbLive.PostgreSQL.Tests;

/// <summary>
/// The SQL tests without a test framework on PostgreSQL: the test database of a test class (<see cref="DbLiveTestDatabase"/>) and the
/// deployment test (<see cref="DbLiveDeploymentTest"/>) deploy a new database and drop it, also after a failed deployment.
/// </summary>
public class TestDatabaseTests(PostgreSqlFixture fixture, ITestOutputHelper output)
	: PostgreSqlDbTests(fixture, output, createDb: false)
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

	[Fact]
	public async Task Connection_string_connects_to_the_test_database()
	{
		using TempProject project = CreateProject();
		await using DbLiveTestDatabase database = await DbLiveTestDatabase.DeployAsync(new FixtureBuilder(CreateBuilder(project)), dropDatabaseOnDispose: true);

		await using NpgsqlConnection cnn = new(database.ConnectionString);
		await cnn.OpenAsync();
		await using NpgsqlCommand cmd = new("select current_database()::text where to_regclass('person') is not null", cnn);

		Assert.Equal(DbName, await cmd.ExecuteScalarAsync());
	}

	/// <summary>The example of a test with two sessions in docs/unit-testing/index.md ("C# tests on the test database"), on PostgreSQL.</summary>
	[Fact]
	public async Task Two_sessions_of_a_test_take_different_jobs_from_a_queue()
	{
		using TempProject project = new TempProject()
			.AddFile("Migrations/001.migration.sql", """
				create table job
				(
				    job_id int generated always as identity primary key,
				    name text not null,
				    taken_at timestamptz null
				);
				""")
			.AddFile("Code/take_job.sql", """
				create or replace function take_job()
				returns int
				language sql
				as
				$$
				    update job
				    set taken_at = now()
				    where job_id = (select job_id from job where taken_at is null order by job_id limit 1 for update skip locked)
				    returning job_id;
				$$;
				""");
		await using DbLiveTestDatabase database = await DbLiveTestDatabase.DeployAsync(new FixtureBuilder(CreateBuilder(project)), dropDatabaseOnDispose: true);

		await using NpgsqlConnection worker1 = new(database.ConnectionString);
		await using NpgsqlConnection worker2 = new(database.ConnectionString);
		await worker1.OpenAsync();
		await worker2.OpenAsync();

		await using NpgsqlCommand addJobs = new("insert into job (name) values ('first'), ('second');", worker1);
		_ = await addJobs.ExecuteNonQueryAsync();

		// the first worker still works on its job: its transaction stays open until the end of the test.
		await using NpgsqlTransaction transaction = await worker1.BeginTransactionAsync();
		await using NpgsqlCommand take1 = new("select take_job()", worker1, transaction);
		await using NpgsqlCommand take2 = new("select take_job()", worker2);

		int job1 = Assert.IsType<int>(await take1.ExecuteScalarAsync());
		int job2 = Assert.IsType<int>(await take2.ExecuteScalarAsync());

		Assert.NotEqual(job1, job2);
	}

	private static TempProject CreateProject() => new TempProject()
		.AddFile("Migrations/001.migration.sql", "create table person (id int not null);")
		.AddFile("Tests/no-person.sql", "select id from person; select 'empty' as assert;");

	/// <summary>The database of the test class, so that it can check that the database exists.</summary>
	private sealed class FixtureBuilder(DbLiveBuilder builder) : IDbLiveFixtureBuilder
	{
		public Task<DbLiveBuilder> GetBuilderAsync() => Task.FromResult(builder);

		public Assembly GetProjectAssembly() => typeof(FixtureBuilder).Assembly;
	}
}
