using Microsoft.Extensions.DependencyInjection;
using NSubstitute.ExceptionExtensions;
using System.Reflection;

namespace DbLive.Tests.Testing;

/// <summary>
/// The run of a migration test by the tester of <see cref="DbLiveTestDatabase"/>, with the server replaced: which steps run, on which
/// database, and what is left after each error.
/// </summary>
public class MigrationTestRunTests
{
	private const string TestPath = "Migrations/007.phones-moved.test.sql";
	private const string SetupPath = "Migrations/007.setup.test.sql";
	private const string DataSql = "insert into dbo.Person (Id, Phones) values (1, null);";

	private readonly List<string> _output = [];

	[Fact]
	public async Task Steps_run_in_a_new_database_that_is_dropped()
	{
		FixtureBuilder fixtureBuilder = new();
		await using DbLiveTestDatabase database = await DbLiveTestDatabase.DeployAsync(fixtureBuilder, dropDatabaseOnDispose: true);
		Database fixtureDatabase = fixtureBuilder.Databases[0];
		fixtureDatabase.Calls.Clear();

		TestRunResult result = await database.Tester.RunTestAsync(_output.Add, TestPath);

		Assert.True(result.IsSuccess, result.ErrorMessage);
		Assert.Equal(2, fixtureBuilder.Databases.Count);
		Assert.Equal(
			[
				"create",
				"deploy up to 6, breaking",
				"data",
				"deploy up to 7",
				$"check {TestPath}",
				"drop"
			],
			fixtureBuilder.Databases[1].Calls
		);
		Assert.True(fixtureBuilder.Databases[1].BuilderIsDisposed);
		Assert.Empty(fixtureDatabase.Calls);
		Assert.False(fixtureDatabase.BuilderIsDisposed);
		Assert.Equal([$"Setup file: {SetupPath}", "Success"], _output);
	}

	[Fact]
	public async Task Every_run_gets_a_database_of_its_own()
	{
		FixtureBuilder fixtureBuilder = new();
		await using DbLiveTestDatabase database = await DbLiveTestDatabase.DeployAsync(fixtureBuilder, dropDatabaseOnDispose: true);

		_ = await database.Tester.RunTestAsync(_output.Add, TestPath);
		_ = await database.Tester.RunTestAsync(_output.Add, @"migrations\007.PHONES-moved.test.sql");

		Assert.Equal(3, fixtureBuilder.Databases.Count);
	}

	[Fact]
	public async Task Sql_test_runs_in_the_database_of_the_fixture()
	{
		FixtureBuilder fixtureBuilder = new();
		await using DbLiveTestDatabase database = await DbLiveTestDatabase.DeployAsync(fixtureBuilder, dropDatabaseOnDispose: true);

		_ = await database.Tester.RunTestAsync(_output.Add, "Tests/a.test.sql");

		Database fixtureDatabase = Assert.Single(fixtureBuilder.Databases);
		Assert.Contains("sql test Tests/a.test.sql", fixtureDatabase.Calls);
	}

	[Fact]
	public async Task Failed_deployment_of_the_earlier_versions_stops_the_test()
	{
		InvalidOperationException error = new("005.breaking.sql failed");

		(TestRunResult result, Database database) = await RunAsync(d => d.FailDeployment(6, error));

		AssertFailed(
			result,
			"The test of migration 7 failed before its data: the migrations of the earlier versions, then their breaking scripts, without the code of the project.",
			"005.breaking.sql failed"
		);
		Assert.Same(error, result.Exception);
		Assert.Equal(["create", "deploy up to 6, breaking", "drop"], database.Calls);
	}

	[Fact]
	public async Task Failed_data_lists_the_tables_that_it_names()
	{
		DbLiveSqlException error = new("Invalid column name 'Phones'.", "Msg 207, Level 16, State 1, Line 1", null);

		(TestRunResult result, Database database) = await RunAsync(d =>
		{
			d.FailData(error);
			d.Da.GetSchemaSnapshotAsync().Returns(new SchemaSnapshot([
				new SchemaObject(SchemaObjectType.Table, "dbo.Person", "", "dbo"),
				new SchemaObject(SchemaObjectType.Column, "dbo.Person.Phone", "varchar(20) null", "dbo.Person")
			]));
		});

		AssertFailed(
			result,
			$"The test of migration 7 failed at its data, '{SetupPath}'. The file runs before the migration, in the schema of the earlier versions with their breaking scripts.",
			"Msg 207, Level 16, State 1, Line 1",
			"The tables it names:",
			"dbo.Person",
			"  Phone varchar(20) null"
		);
		Assert.Same(error, result.Exception);
		Assert.Equal(["create", "deploy up to 6, breaking", "data", "drop"], database.Calls);
	}

	[Fact]
	public async Task Failed_data_keeps_its_error_when_the_tables_cannot_be_read()
	{
		(TestRunResult result, _) = await RunAsync(d =>
		{
			d.FailData(new DbLiveSqlException("wrong column"));
			d.Da.GetSchemaSnapshotAsync().ThrowsAsync(new TimeoutException("catalog"));
		});

		Assert.EndsWith($"{Environment.NewLine}wrong column", result.ErrorMessage);
	}

	[Fact]
	public async Task Failed_migration_is_named()
	{
		InvalidOperationException error = new("007.migration.sql failed");

		(TestRunResult result, Database database) = await RunAsync(d => d.FailDeployment(7, error));

		AssertFailed(
			result,
			$"The test of migration 7 failed at the migration, on the data of '{SetupPath}'. The breaking scripts of the earlier versions had run: a migration works both with them and without them.",
			"007.migration.sql failed"
		);
		Assert.Same(error, result.Exception);
		Assert.Equal(["create", "deploy up to 6, breaking", "data", "deploy up to 7", "drop"], database.Calls);
	}

	[Fact]
	public async Task Failed_check_is_named()
	{
		(TestRunResult result, Database database) = await RunAsync(d => d.CheckResult = new TestRunResult { ErrorMessage = "Expected rows not found: 1", Output = "rows" });

		string step = $"The test of migration 7 failed at the check, '{TestPath}', after the migration.";
		Assert.False(result.IsSuccess);
		Assert.Equal($"{step}{Environment.NewLine}Expected rows not found: 1", result.ErrorMessage);
		Assert.Equal($"{step}{Environment.NewLine}rows", _output[^1]);
		Assert.Equal("drop", database.Calls[^1]);
	}

	[Fact]
	public async Task Failed_drop_after_a_failed_test_goes_to_the_output()
	{
		(TestRunResult result, Database database) = await RunAsync(d =>
		{
			d.FailDeployment(7, new InvalidOperationException("007.migration.sql failed"));
			d.DropError = new TimeoutException("drop failed");
		});

		Assert.EndsWith("007.migration.sql failed", result.ErrorMessage);
		Assert.Contains(_output, line => line.StartsWith("The database was not dropped after the failed test: System.TimeoutException: drop failed", StringComparison.Ordinal));
		Assert.True(database.BuilderIsDisposed);
	}

	[Fact]
	public async Task Failed_drop_after_a_passed_test_is_thrown()
	{
		FixtureBuilder fixtureBuilder = new(d => d.DropError = new TimeoutException("drop failed"));
		await using DbLiveTestDatabase database = await DbLiveTestDatabase.DeployAsync(fixtureBuilder, dropDatabaseOnDispose: true);

		_ = await Assert.ThrowsAsync<TimeoutException>(() => database.Tester.RunTestAsync(_output.Add, TestPath));

		Assert.True(fixtureBuilder.Databases[1].BuilderIsDisposed);
	}

	[Fact]
	public async Task Database_stays_when_the_one_of_the_fixture_does()
	{
		FixtureBuilder fixtureBuilder = new();
		await using DbLiveTestDatabase database = await DbLiveTestDatabase.DeployAsync(fixtureBuilder, dropDatabaseOnDispose: false);

		_ = await database.Tester.RunTestAsync(_output.Add, TestPath);

		Assert.DoesNotContain("drop", fixtureBuilder.Databases[1].Calls);
		Assert.True(fixtureBuilder.Databases[1].BuilderIsDisposed);
		// the name, without the password of the connection string.
		Assert.Contains("The database of the test was not dropped: DbLive--2", _output);
		Assert.DoesNotContain(_output, line => line.Contains("secret"));
	}

	[Fact]
	public async Task Builder_of_the_fixture_again_fails_and_stays_usable()
	{
		FixtureBuilder fixtureBuilder = new();
		await using DbLiveTestDatabase database = await DbLiveTestDatabase.DeployAsync(fixtureBuilder, dropDatabaseOnDispose: true);
		fixtureBuilder.ReturnFirstBuilder = true;

		InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(() => database.Tester.RunTestAsync(_output.Add, TestPath));

		Assert.StartsWith($"The migration test '{TestPath}' did not run: the fixture builder returned the builder of the SQL tests again.", ex.Message);
		Assert.DoesNotContain("drop", fixtureBuilder.Databases[0].Calls);
		Assert.False(fixtureBuilder.Databases[0].BuilderIsDisposed);
	}

	[Fact]
	public async Task Database_of_the_fixture_again_fails_and_is_not_dropped()
	{
		FixtureBuilder fixtureBuilder = new() { SameDatabaseName = true };
		await using DbLiveTestDatabase database = await DbLiveTestDatabase.DeployAsync(fixtureBuilder, dropDatabaseOnDispose: true);

		InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(() => database.Tester.RunTestAsync(_output.Add, TestPath));

		Assert.StartsWith($"The migration test '{TestPath}' did not run: the fixture builder gave the database of the SQL tests again.", ex.Message);
		Assert.Empty(fixtureBuilder.Databases[1].Calls);
		Assert.True(fixtureBuilder.Databases[1].BuilderIsDisposed);
	}

	[Fact]
	public async Task Database_that_was_not_created_is_not_dropped()
	{
		FixtureBuilder fixtureBuilder = new(d => d.CreateError = new InvalidOperationException("Database 'DbLive--2' already exists."));
		await using DbLiveTestDatabase database = await DbLiveTestDatabase.DeployAsync(fixtureBuilder, dropDatabaseOnDispose: true);

		InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(() => database.Tester.RunTestAsync(_output.Add, TestPath));

		Assert.StartsWith($"The migration test '{TestPath}' did not run: its database was not created.", ex.Message);
		Assert.EndsWith("Database 'DbLive--2' already exists.", ex.Message);
		Assert.Equal(["create"], fixtureBuilder.Databases[1].Calls);
	}

	[Fact]
	public async Task Transaction_of_the_caller_stops_the_test_before_anything_else()
	{
		FixtureBuilder fixtureBuilder = new();
		await using DbLiveTestDatabase database = await DbLiveTestDatabase.DeployAsync(fixtureBuilder, dropDatabaseOnDispose: true);

		Task run;
		using (new TransactionScope(TransactionScopeAsyncFlowOption.Enabled))
		{
			run = database.Tester.RunTestAsync(_output.Add, TestPath);
		}

		_ = await Assert.ThrowsAsync<NotSupportedException>(() => run);
		_ = Assert.Single(fixtureBuilder.Databases);
	}

	private async Task<(TestRunResult Result, Database Database)> RunAsync(Action<Database> configure)
	{
		FixtureBuilder fixtureBuilder = new(configure);
		await using DbLiveTestDatabase database = await DbLiveTestDatabase.DeployAsync(fixtureBuilder, dropDatabaseOnDispose: true);
		TestRunResult result = await database.Tester.RunTestAsync(_output.Add, TestPath);
		return (result, fixtureBuilder.Databases[1]);
	}

	private void AssertFailed(TestRunResult result, params string[] lines)
	{
		string message = string.Join(Environment.NewLine, lines);
		Assert.False(result.IsSuccess);
		Assert.Equal(message, result.ErrorMessage);
		Assert.Contains(message, _output);
	}

	/// <summary>
	/// A new database on every call, the first one for the SQL tests. <paramref name="configure"/> changes the databases after it.
	/// </summary>
	private sealed class FixtureBuilder(Action<Database>? configure = null) : IDbLiveFixtureBuilder
	{
		public List<Database> Databases { get; } = [];

		public bool SameDatabaseName { get; init; }

		public bool ReturnFirstBuilder { get; set; }

		public Task<DbLiveBuilder> GetBuilderAsync()
		{
			if (ReturnFirstBuilder)
			{
				return Task.FromResult(Databases[0].Builder);
			}

			Database database = new($"DbLive--{(SameDatabaseName ? 1 : Databases.Count + 1)}");
			if (Databases.Count > 0) configure?.Invoke(database);
			Databases.Add(database);
			return Task.FromResult(database.Builder);
		}

		public Assembly GetProjectAssembly() => typeof(FixtureBuilder).Assembly;
	}

	private sealed class Database
	{
		private readonly IDbLive _dbLive = Substitute.For<IDbLive>();
		private readonly Dictionary<long, Exception> _deploymentErrors = [];
		private Exception? _dataError;

		public Database(string name)
		{
			_dbLive.DeployAsync(Arg.Any<DeployParameters>()).Returns(ci =>
			{
				DeployParameters parameters = ci.Arg<DeployParameters>();
				long? version = parameters.UpToMigrationVersion;
				return Call(
					$"deploy{(version is null ? "" : $" up to {version}")}{(parameters.DeployBreaking ? ", breaking" : "")}{(parameters.DeployCode ? ", code" : "")}",
					version is null ? null : _deploymentErrors.GetValueOrDefault(version.Value)
				);
			});
			Da.CreateDBAsync(false).Returns(_ => Call("create", CreateError));
			Da.DropDbAsync().Returns(_ => Call("drop", DropError));
			Da.ExecuteTestSetupAsync(DataSql, TranIsolationLevel.Serializable, TimeSpan.FromMinutes(1)).Returns(_ => Call("data", _dataError));
			Da.GetSchemaSnapshotAsync().Returns(new SchemaSnapshot([]));

			IDbLiveProject project = Substitute.For<IDbLiveProject>();
			project.GetMigrationTestsAsync().Returns([
				new MigrationTestItem
				{
					Version = 7,
					Name = "007.phones-moved.test.sql",
					FileData = new FileData { Content = "-- check", RelativePath = TestPath },
					SetupFileData = new FileData { Content = DataSql, RelativePath = SetupPath }
				}
			]);

			IUnitTestItemRunner itemRunner = Substitute.For<IUnitTestItemRunner>();
			itemRunner.RunTestAsync(Arg.Any<TestItem>()).Returns(async ci =>
			{
				// without the data: the setup has run before the migration.
				Assert.Null(ci.Arg<TestItem>().SetupFileData);
				await Call($"check {ci.Arg<TestItem>().FileData.RelativePath}", null);
				return CheckResult;
			});

			IDbLiveTester tester = Substitute.For<IDbLiveTester>();
			tester.RunTestAsync(Arg.Any<Action<string>>(), Arg.Any<string>()).Returns(async ci =>
			{
				await Call($"sql test {ci.Arg<string>()}", null);
				return new TestRunResult { IsSuccess = true };
			});

			ISettingsAccessor settings = Substitute.For<ISettingsAccessor>();
			settings.GetProjectSettingsAsync().Returns(new DbLiveSettings());

			Builder = new DbLiveBuilder()
				.SetDbConnection($"Server=test;Database={name};User Id=sa;Password=secret")
				.ConfigureServices(services => services
					.AddSingleton(_dbLive)
					.AddSingleton(Da)
					.AddSingleton(project)
					.AddSingleton(itemRunner)
					.AddSingleton(tester)
					.AddSingleton(settings));
		}

		public IDbLiveDA Da { get; } = Substitute.For<IDbLiveDA>();

		public DbLiveBuilder Builder { get; }

		/// <summary>What ran on the database, in order.</summary>
		public List<string> Calls { get; } = [];

		public Exception? CreateError { get; set; }

		public Exception? DropError { get; set; }

		public TestRunResult CheckResult { get; set; } = new() { IsSuccess = true, Output = "Success" };

		public bool BuilderIsDisposed
		{
			get
			{
				try
				{
					_ = Builder.CreateTester();
					return false;
				}
				catch (ObjectDisposedException)
				{
					return true;
				}
			}
		}

		public void FailDeployment(long upToVersion, Exception error) => _deploymentErrors[upToVersion] = error;

		public void FailData(Exception error) => _dataError = error;

		private Task Call(string name, Exception? error)
		{
			Calls.Add(name);
			return error is null ? Task.CompletedTask : Task.FromException(error);
		}
	}
}
