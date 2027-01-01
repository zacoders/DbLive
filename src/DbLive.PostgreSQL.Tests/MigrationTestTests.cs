using DbLive.Adapter;
using DbLive.Testing;
using Npgsql;
using System.Reflection;

namespace DbLive.PostgreSQL.Tests;

/// <summary>
/// The tests of migrations on PostgreSQL ("Migration tests" in the docs), run by the tester of a test database as <c>[SqlFact]</c> does:
/// each in a new database, at the version before its migration, with the data of the test.
/// </summary>
public class MigrationTestTests(PostgreSqlFixture fixture, ITestOutputHelper output)
{
	private const string PhonesMoved = "Migrations/005.phones-moved.test.sql";

	private const string CreatePhones = "create table person_phone (person_id int not null, phone text not null);\n";

	private const string MovePhones =
		CreatePhones + "insert into person_phone (person_id, phone) select person_id, phone from person where phone is not null;";

	/// <summary>
	/// The example of the docs. On empty tables all three pass: the deployment of the fixture and its SQL tests do not see the mistakes.
	/// </summary>
	[Theory]
	[InlineData("where is_active", "failed at the migration, on the data of 'Migrations/005.setup.test.sql'", "null value in column \"phone\"")]
	[InlineData("where is_active and phone is not null", "failed at the check, 'Migrations/005.phones-moved.test.sql'", "Expected rows not found: 1", "3, \"333\"")]
	[InlineData("where phone is not null")]
	public async Task Lost_rows_and_rows_that_do_not_fit_fail_the_test(string where, params string[] errors)
	{
		using TempProject project = CreateProject(CreatePhones + $"insert into person_phone (person_id, phone) select person_id, phone from person {where};");
		FixtureBuilder fixtureBuilder = CreateFixtureBuilder(project);
		await using DbLiveTestDatabase database = await DbLiveTestDatabase.DeployAsync(fixtureBuilder, dropDatabaseOnDispose: true);
		await database.Tester.RunAllTestsAsync();

		TestRunResult result = await database.Tester.RunTestAsync(output.WriteLine, PhonesMoved);

		Assert.Equal(errors.Length == 0, result.IsSuccess);
		Assert.All(errors, error => Assert.Contains(error, result.ErrorMessage));
		Assert.Equal(2, fixtureBuilder.Names.Count);
		Assert.True(await DbExistsAsync(fixtureBuilder.Names[0]));
		Assert.False(await DbExistsAsync(fixtureBuilder.Names[1]));
	}

	/// <summary>
	/// On a new database all migrations run before the first breaking script, so only this test has the state of a database that got
	/// version 4 with an earlier release.
	/// </summary>
	[Fact]
	public async Task Column_dropped_by_the_breaking_script_of_an_earlier_version_fails_the_migration()
	{
		using TempProject project = CreateProject(MovePhones)
			.AddFile("Migrations/004.migration.sql", "select 1;")
			.AddFile("Migrations/004.breaking.sql", "alter table person drop column phone;")
			.AddFile("Migrations/005.setup.test.sql", "insert into person (person_id, name, is_active) values (1, 'Ann', true);");

		TestRunResult result = await RunAsync(project, PhonesMoved);

		Assert.False(result.IsSuccess);
		Assert.Contains("The test of migration 5 failed at the migration", result.ErrorMessage);
		Assert.Contains("column \"phone\" does not exist", result.ErrorMessage);
		_ = Assert.IsType<MigrationDeploymentException>(result.Exception);
	}

	[Fact]
	public async Task Migration_without_a_transaction_can_be_tested()
	{
		using TempProject project = CreateProject(MovePhones)
			// "create index concurrently" fails in a transaction, also in the one of a file with several statements.
			.AddFile("Migrations/006.migration.sql", "create index concurrently ix_person_phone on person_phone (person_id);")
			.AddFile("Migrations/006.migration.settings.json", """{ "TransactionWrapLevel": "None" }""")
			.AddFile("Migrations/006.setup.test.sql", "insert into person_phone (person_id, phone) values (1, '111');")
			.AddFile("Migrations/006.index-is-valid.test.sql", """
				select indisvalid from pg_index where indexrelid = 'ix_person_phone'::regclass;
				select 'rows' as assert;
				select true as indisvalid;
				""");

		TestRunResult result = await RunAsync(project, "Migrations/006.index-is-valid.test.sql");

		Assert.True(result.IsSuccess, result.ErrorMessage);
	}

	/// <summary>
	/// The migration is committed before the check: in one transaction PostgreSQL fails with "unsafe use of new value".
	/// </summary>
	[Fact]
	public async Task Check_uses_an_enum_value_that_the_migration_adds()
	{
		using TempProject project = new TempProject()
			.AddFile("Migrations/001.migration.sql", "create type status as enum ('new'); create table job (id int not null, status status not null);")
			.AddFile("Migrations/002.migration.sql", "alter type status add value 'done';")
			.AddFile("Migrations/002.setup.test.sql", "insert into job (id, status) values (1, 'new');")
			.AddFile("Migrations/002.job-can-be-done.test.sql", """
				update job set status = 'done';
				select id, status from job;
				select 'rows' as assert;
				select 1 as id, 'done'::status as status;
				""");

		TestRunResult result = await RunAsync(project, "Migrations/002.job-can-be-done.test.sql");

		Assert.True(result.IsSuccess, result.ErrorMessage);
	}

	[Fact]
	public async Task Wrong_column_in_the_data_lists_the_columns_of_the_table()
	{
		using TempProject project = CreateProject(MovePhones)
			.AddFile("Migrations/001.migration.sql", """
				create table city (id int primary key);
				create table person
				(
				    person_id int not null
				  , name text not null constraint person_name_check check (name <> '')
				  , phone text null
				  , is_active boolean not null
				  , city_id int null references city (id)
				);
				""")
			.AddFile("Migrations/005.setup.test.sql", "insert into person (id, name) values (1, 'Ann');");

		TestRunResult result = await RunAsync(project, PhonesMoved);

		Assert.False(result.IsSuccess);
		string message = result.ErrorMessage!;
		Assert.Contains("The test of migration 5 failed at its data, 'Migrations/005.setup.test.sql'.", message);
		Assert.Contains("column \"id\" of relation \"person\" does not exist", message);
		Assert.Contains("The tables it names:", message);
		Assert.Contains("  person_id integer not null", message);
		Assert.Contains("  constraint person_city_id_fkey FOREIGN KEY (city_id) REFERENCES city(id)", message);
		Assert.Contains("  constraint person_name_check CHECK", message);
		// the table that the migration creates does not exist yet.
		Assert.DoesNotContain("person_phone", message);
	}

	/// <summary>A database that the test did not create is not changed and not dropped.</summary>
	[Fact]
	public async Task Database_that_exists_fails_the_test_and_stays()
	{
		using TempProject project = CreateProject(MovePhones);
		string name = $"DbLive--{Guid.NewGuid()}";
		// another connection string of one database, so only the server sees that it is the same.
		int call = 0;
		FixtureBuilder fixtureBuilder = CreateFixtureBuilder(project, () => new NpgsqlConnectionStringBuilder(fixture.PostgresDBConnectionString)
		{
			Database = name,
			ApplicationName = $"call {++call}"
		}.ConnectionString);
		await using DbLiveTestDatabase database = await DbLiveTestDatabase.DeployAsync(fixtureBuilder, dropDatabaseOnDispose: true);

		InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(() => database.Tester.RunTestAsync(output.WriteLine, PhonesMoved));

		Assert.StartsWith($"The migration test '{PhonesMoved}' did not run: its database was not created.", ex.Message);
		Assert.Contains($"database \"{name}\" already exists", ex.Message);
		Assert.True(await DbExistsAsync(name));
	}

	private async Task<TestRunResult> RunAsync(TempProject project, string testPath)
	{
		await using DbLiveTestDatabase database = await DbLiveTestDatabase.DeployAsync(CreateFixtureBuilder(project), dropDatabaseOnDispose: true);
		return await database.Tester.RunTestAsync(output.WriteLine, testPath);
	}

	/// <summary>Version 5 moves the phones of the persons to a table of their own.</summary>
	private static TempProject CreateProject(string movePhones) => new TempProject()
		.AddFile("Migrations/001.migration.sql", "create table person (person_id int not null, name text not null, phone text null, is_active boolean not null);")
		.AddFile("Migrations/005.migration.sql", movePhones)
		.AddFile("Migrations/005.setup.test.sql", """
			insert into person (person_id, name, phone, is_active)
			values (1, 'Ann', '111', true), (2, 'Bob', null, true), (3, 'Eve', '333', false);
			""")
		.AddFile(PhonesMoved, """
			select person_id, phone from person_phone;
			select 'rows-unordered' as assert;
			select * from (values (1, '111'), (3, '333')) v (person_id, phone);
			""");

	private FixtureBuilder CreateFixtureBuilder(TempProject project, Func<string>? getConnectionString = null) => new(() => new DbLiveBuilder()
		.ConfigureServices(s => s.AddXUnitLogger(output))
		.PostgreSQL()
		.SetDbConnection(getConnectionString is null ? fixture.PostgresDBConnectionString.SetRandomPostgreSqlDatabaseName() : getConnectionString())
		.SetScriptsFolder(project.Path));

	private async Task<bool> DbExistsAsync(string name)
	{
		await using NpgsqlConnection cnn = new(fixture.PostgresDBConnectionString);
		await cnn.OpenAsync();
		await using NpgsqlCommand cmd = new("select exists(select 1 from pg_database where datname = @name)", cnn);
		_ = cmd.Parameters.AddWithValue("name", name);
		return (bool)(await cmd.ExecuteScalarAsync())!;
	}

	private sealed class FixtureBuilder(Func<DbLiveBuilder> createBuilder) : IDbLiveFixtureBuilder
	{
		/// <summary>The databases, in the order of the calls: the one of the SQL tests, then one for each migration test.</summary>
		public List<string> Names { get; } = [];

		public Task<DbLiveBuilder> GetBuilderAsync()
		{
			DbLiveBuilder builder = createBuilder();
			Names.Add(new NpgsqlConnectionStringBuilder(builder.GetRequiredService<IDbLiveDbConnection>().ConnectionString).Database!);
			return Task.FromResult(builder);
		}

		public Assembly GetProjectAssembly() => typeof(FixtureBuilder).Assembly;
	}
}
