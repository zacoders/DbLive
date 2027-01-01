using DbLive.Adapter;
using DbLive.Testing;
using Microsoft.Data.SqlClient;
using System.Reflection;

namespace DbLive.MSSQL.Tests;

/// <summary>
/// The tests of migrations on SQL Server ("Migration tests" in the docs), run by the tester of a test database as <c>[SqlFact]</c> does:
/// each in a new database, at the version before its migration, with the data of the test.
/// </summary>
public class MigrationTestTests(SqlServerIntegrationFixture fixture, ITestOutputHelper output)
{
	private const string PhonesMoved = "Migrations/005.phones-moved.test.sql";

	private const string CreatePhones = "create table dbo.PersonPhones (PersonId int not null, Phone nvarchar(20) not null);\ngo\n";

	private const string MovePhones =
		CreatePhones + "insert into dbo.PersonPhones (PersonId, Phone) select PersonId, Phone from dbo.Person where Phone is not null;";

	/// <summary>
	/// The example of the docs. On empty tables all three pass: the deployment of the fixture and its SQL tests do not see the mistakes.
	/// </summary>
	[Theory]
	[InlineData("where IsActive = 1", "failed at the migration, on the data of 'Migrations/005.setup.test.sql'", "Cannot insert the value NULL into column 'Phone'")]
	[InlineData("where IsActive = 1 and Phone is not null", "failed at the check, 'Migrations/005.phones-moved.test.sql'", "Expected rows not found: 1", "3, \"333\"")]
	[InlineData("where Phone is not null")]
	public async Task Lost_rows_and_rows_that_do_not_fit_fail_the_test(string where, params string[] errors)
	{
		using TempProject project = CreateProject(CreatePhones + $"insert into dbo.PersonPhones (PersonId, Phone) select PersonId, Phone from dbo.Person {where};");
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
			.AddFile("Migrations/004.breaking.sql", "alter table dbo.Person drop column Phone;")
			.AddFile("Migrations/005.setup.test.sql", "insert into dbo.Person (PersonId, Name, IsActive) values (1, 'Ann', 1);");

		TestRunResult result = await RunAsync(project, PhonesMoved);

		Assert.False(result.IsSuccess);
		Assert.Contains("The test of migration 5 failed at the migration", result.ErrorMessage);
		Assert.Contains("Invalid column name 'Phone'", result.ErrorMessage);
		_ = Assert.IsType<MigrationDeploymentException>(result.Exception);
	}

	/// <summary>
	/// Its own breaking script has not run, and neither have a later migration, the code and AfterDeploy, which may need it.
	/// </summary>
	[Fact]
	public async Task Only_BeforeDeploy_and_the_migrations_up_to_the_version_run()
	{
		using TempProject project = CreateProject(MovePhones)
			.AddFile("BeforeDeploy/schema.sql", "if schema_id('app') is null exec ('create schema app');")
			.AddFile("Migrations/005.breaking.sql", "alter table dbo.Person drop column Phone;")
			.AddFile("Migrations/006.migration.sql", "create table app.Later (Id int not null);")
			.AddFile("Code/dbo.GetLater.sql", "create or alter view dbo.GetLater as select Id from app.Later;")
			.AddFile("Code/later.breaking.sql", "drop table if exists app.Old;")
			.AddFile("AfterDeploy/later.sql", "if not exists (select * from app.Later) insert into app.Later (Id) values (1);")
			.AddFile("Migrations/005.state.test.sql", """
				select
				    col_length('dbo.Person', 'Phone') as OldColumn
				  , schema_id('app') - schema_id('app') as BeforeDeploy
				  , object_id('app.Later') as Later
				  , object_id('dbo.GetLater') as Code;

				select 'rows' as assert;

				select 40 as OldColumn, 0 as BeforeDeploy, null as Later, null as Code;
				""");

		TestRunResult result = await RunAsync(project, "Migrations/005.state.test.sql");

		Assert.True(result.IsSuccess, result.ErrorMessage);
	}

	[Fact]
	public async Task Migration_without_a_transaction_can_be_tested()
	{
		// "alter database" fails in a transaction, with Msg 226.
		using TempProject project = CreateProject(MovePhones + "\ngo\nalter database current set recursive_triggers on;")
			.AddFile("Migrations/005.migration.settings.json", """{ "TransactionWrapLevel": "None" }""");

		TestRunResult result = await RunAsync(project, PhonesMoved);

		Assert.True(result.IsSuccess, result.ErrorMessage);
	}

	[Fact]
	public async Task Project_in_one_transaction_can_be_tested()
	{
		using TempProject project = CreateProject(MovePhones)
			.AddFile("settings.json", """{ "TransactionWrapLevel": "Deployment" }""");

		TestRunResult result = await RunAsync(project, PhonesMoved);

		Assert.True(result.IsSuccess, result.ErrorMessage);
	}

	[Fact]
	public async Task Wrong_column_in_the_data_lists_the_columns_of_the_table()
	{
		using TempProject project = CreateProject(MovePhones)
			.AddFile("Migrations/001.migration.sql", """
				create table dbo.City (Id int not null constraint PK_City primary key);
				create table dbo.Person
				(
				    PersonId int not null
				  , Name nvarchar(50) not null constraint CK_Person_Name check (Name <> '')
				  , Phone nvarchar(20) null
				  , IsActive bit not null
				  , CityId int null constraint FK_Person_City references dbo.City (Id)
				);
				""")
			.AddFile("Migrations/005.setup.test.sql", "insert into [dbo].[Person] (Id, Name) values (1, 'Ann');");

		TestRunResult result = await RunAsync(project, PhonesMoved);

		Assert.False(result.IsSuccess);
		string message = result.ErrorMessage!;
		Assert.Contains("The test of migration 5 failed at its data, 'Migrations/005.setup.test.sql'.", message);
		Assert.Contains("Msg 207", message);
		Assert.Contains("Invalid column name 'Id'", message);
		Assert.Contains("The tables it names:", message);
		Assert.Contains("  PersonId int not null", message);
		Assert.Contains("  constraint FK_Person_City foreign key (CityId) references dbo.City (Id)", message);
		Assert.Contains("  constraint CK_Person_Name check ([Name]<>'')", message);
		// the table that the migration creates does not exist yet.
		Assert.DoesNotContain("PersonPhones", message);
	}

	/// <summary>The data is committed before the migration, and the transaction of the check is rolled back, as the one of a SQL test.</summary>
	[Fact]
	public async Task Tests_of_a_version_do_not_see_each_other_and_run_in_any_order()
	{
		using TempProject project = CreateProject(MovePhones)
			.AddFile("Migrations/005.old-phone-deleted.test.sql", """
				delete from dbo.PersonPhones;
				select PersonId from dbo.PersonPhones;
				select 'empty' as assert;
				""");
		FixtureBuilder fixtureBuilder = CreateFixtureBuilder(project);
		await using DbLiveTestDatabase database = await DbLiveTestDatabase.DeployAsync(fixtureBuilder, dropDatabaseOnDispose: true);

		foreach (string test in new[] { "Migrations/005.old-phone-deleted.test.sql", PhonesMoved, "Migrations/005.old-phone-deleted.test.sql" })
		{
			TestRunResult result = await database.Tester.RunTestAsync(output.WriteLine, test);
			Assert.True(result.IsSuccess, result.ErrorMessage);
		}

		Assert.Equal(4, fixtureBuilder.Names.Distinct().Count());
	}

	/// <summary>A database that the test did not create is not changed and not dropped.</summary>
	[Fact]
	public async Task Database_that_exists_fails_the_test_and_stays()
	{
		using TempProject project = CreateProject(MovePhones);
		string name = $"DbLive--{Guid.NewGuid()}";
		// another connection string of one database, so only the server sees that it is the same.
		int call = 0;
		FixtureBuilder fixtureBuilder = CreateFixtureBuilder(project, () => new SqlConnectionStringBuilder(fixture.MasterDbConnectionString)
		{
			InitialCatalog = name,
			ApplicationName = $"call {++call}"
		}.ConnectionString);
		await using DbLiveTestDatabase database = await DbLiveTestDatabase.DeployAsync(fixtureBuilder, dropDatabaseOnDispose: true);

		InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(() => database.Tester.RunTestAsync(output.WriteLine, PhonesMoved));

		Assert.StartsWith($"The migration test '{PhonesMoved}' did not run: its database was not created.", ex.Message);
		Assert.Contains($"Database '{name}' already exists.", ex.Message);
		Assert.True(await DbExistsAsync(name));
	}

	[Fact]
	public async Task Wrong_names_of_a_test_stop_a_deployment_before_the_database_is_created()
	{
		foreach ((string file, Type error) in new[]
		{
			("Migrations/005.phones.tests.sql", typeof(InvalidScriptNamesException)),
			("Migrations/001.phones.test.sql", typeof(MigrationTestFilesException)),
			("Migrations/006.phones.test.sql", typeof(MigrationItemMustExistsException)),
			("Migrations/005.setup.sql", typeof(DuplicateMigrationItemException)),
			("Migrations/setup.test.sql", typeof(InvalidMigrationVersionException))
		})
		{
			using TempProject project = CreateProject(MovePhones).AddFile(file, "select 1;");
			FixtureBuilder fixtureBuilder = CreateFixtureBuilder(project);
			await using DbLiveBuilder builder = await fixtureBuilder.GetBuilderAsync();

			_ = await Assert.ThrowsAsync(error, () => builder.CreateDeployer().DeployAsync(DeployParameters.Default with { CreateDbIfNotExists = true }));

			Assert.False(await DbExistsAsync(fixtureBuilder.Names[0]));
		}
	}

	/// <summary>A project of DbLive 2 with a migration "005.phones.test.sql": the name that the error suggests runs nothing again.</summary>
	[Fact]
	public async Task Applied_migration_with_a_new_name_does_not_run_again()
	{
		using TempProject project = new TempProject().AddFile("Migrations/005.phones.sql", "create table dbo.Phones (Id int not null);");
		FixtureBuilder fixtureBuilder = CreateFixtureBuilder(project);
		await using DbLiveTestDatabase database = await DbLiveTestDatabase.DeployAsync(fixtureBuilder, dropDatabaseOnDispose: true);

		using TempProject renamed = new TempProject().AddFile("Migrations/005.phones-test.sql", "create table dbo.Phones (Id int not null);");
		await using DbLiveBuilder builder = new DbLiveBuilder().LogToXUnitOutput(output).SqlServer().SetDbConnection(database.ConnectionString).SetScriptsFolder(renamed.Path);
		await builder.CreateDeployer().DeployAsync(DeployParameters.Default);
	}

	private async Task<TestRunResult> RunAsync(TempProject project, string testPath)
	{
		await using DbLiveTestDatabase database = await DbLiveTestDatabase.DeployAsync(CreateFixtureBuilder(project), dropDatabaseOnDispose: true);
		return await database.Tester.RunTestAsync(output.WriteLine, testPath);
	}

	/// <summary>Version 5 moves the phones of the persons to a table of their own.</summary>
	private static TempProject CreateProject(string movePhones) => new TempProject()
		.AddFile("Migrations/001.migration.sql", "create table dbo.Person (PersonId int not null, Name nvarchar(50) not null, Phone nvarchar(20) null, IsActive bit not null);")
		.AddFile("Migrations/005.migration.sql", movePhones)
		.AddFile("Migrations/005.setup.test.sql", """
			insert into dbo.Person (PersonId, Name, Phone, IsActive)
			values (1, 'Ann', '111', 1), (2, 'Bob', null, 1), (3, 'Eve', '333', 0);
			""")
		.AddFile(PhonesMoved, """
			select PersonId, Phone from dbo.PersonPhones;
			select 'rows-unordered' as assert;
			select * from (values (1, '111'), (3, '333')) v (PersonId, Phone);
			""");

	private FixtureBuilder CreateFixtureBuilder(TempProject project, Func<string>? getConnectionString = null) => new(() => new DbLiveBuilder()
		.LogToXUnitOutput(output)
		.SqlServer()
		.SetDbConnection(getConnectionString is null ? fixture.MasterDbConnectionString.SetRandomMsSqlDatabaseName() : getConnectionString())
		.SetScriptsFolder(project.Path));

	private async Task<bool> DbExistsAsync(string name)
	{
		await using SqlConnection cnn = new(fixture.MasterDbConnectionString);
		await cnn.OpenAsync();
		await using SqlCommand cmd = new("select count(*) from sys.databases where name = @name", cnn);
		_ = cmd.Parameters.AddWithValue("name", name);
		return (int)(await cmd.ExecuteScalarAsync())! == 1;
	}

	private sealed class FixtureBuilder(Func<DbLiveBuilder> createBuilder) : IDbLiveFixtureBuilder
	{
		/// <summary>The databases, in the order of the calls: the one of the SQL tests, then one for each migration test.</summary>
		public List<string> Names { get; } = [];

		public Task<DbLiveBuilder> GetBuilderAsync()
		{
			DbLiveBuilder builder = createBuilder();
			Names.Add(new SqlConnectionStringBuilder(builder.GetRequiredService<IDbLiveDbConnection>().ConnectionString).InitialCatalog);
			return Task.FromResult(builder);
		}

		public Assembly GetProjectAssembly() => typeof(FixtureBuilder).Assembly;
	}
}
