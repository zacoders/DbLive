using System.Data.Common;

namespace DbLive.Testing;

/// <summary>
/// Runs one test of a migration, each in a new database of its own: the earlier versions with their breaking scripts, the data of the
/// test, the migration, the check, and the drop of the database. The data and the migration commit as in production, so a migration
/// with <c>TransactionWrapLevel</c> <c>None</c> can be tested too.
/// </summary>
/// <param name="fixtureBuilder">Gives the new database.</param>
/// <param name="fixtureDatabase">The database of the SQL tests, from the same fixture builder. No migration test runs in it.</param>
/// <param name="dropDatabase">Drops the database after the test. Without it the database stays, as the one of the SQL tests does.</param>
internal sealed class MigrationTestRunner(IDbLiveFixtureBuilder fixtureBuilder, DbLiveBuilder fixtureDatabase, bool dropDatabase)
{
	private const string NewDatabaseRule =
		"A migration test runs in a new database, so GetBuilderAsync of the fixture builder must return a new builder "
		+ "with the name of a database that does not exist yet, on every call.";

	/// <returns>The result. A step that failed is a failed test, not an exception.</returns>
	/// <exception cref="InvalidOperationException">The fixture builder gave no new database. The test did not run, and no database was
	/// dropped.</exception>
	public async Task<TestRunResult> RunTestAsync(MigrationTestItem test, Action<string> writeLine)
	{
		DbLiveBuilder builder = await fixtureBuilder.GetBuilderAsync().ConfigureAwait(false);

		// not disposed: the fixture still uses it.
		if (ReferenceEquals(builder, fixtureDatabase))
		{
			throw new InvalidOperationException(
				$"The migration test '{test.FileData.RelativePath}' did not run: the fixture builder returned the builder of the SQL tests again. {NewDatabaseRule}"
			);
		}

		try
		{
			await CreateDatabaseAsync(builder, test).ConfigureAwait(false);

			TestRunResult result;

			try
			{
				result = await RunStepsAsync(builder, test, writeLine).ConfigureAwait(false);
			}
			catch
			{
				await DropDatabaseAsync(builder, writeLine, testPassed: false).ConfigureAwait(false);
				throw;
			}

			await DropDatabaseAsync(builder, writeLine, result.IsSuccess).ConfigureAwait(false);

			return result;
		}
		finally
		{
			await builder.DisposeAsync().ConfigureAwait(false);
		}
	}

	/// <summary>
	/// Creates the database itself, before the first deployment: only a database that did not exist is changed and dropped.
	/// </summary>
	private async Task CreateDatabaseAsync(DbLiveBuilder builder, MigrationTestItem test)
	{
		if (GetConnectionString(builder) == GetConnectionString(fixtureDatabase))
		{
			throw new InvalidOperationException(
				$"The migration test '{test.FileData.RelativePath}' did not run: the fixture builder gave the database of the SQL tests again. {NewDatabaseRule}"
			);
		}

		try
		{
			await builder.GetRequiredService<IDbLiveDA>().CreateDBAsync(skipIfExists: false).ConfigureAwait(false);
		}
		catch (Exception ex)
		{
			throw new InvalidOperationException(
				$"The migration test '{test.FileData.RelativePath}' did not run: its database was not created. {NewDatabaseRule}{Environment.NewLine}{ex.GetSqlErrorOrMessage()}",
				ex
			);
		}
	}

	private static async Task<TestRunResult> RunStepsAsync(DbLiveBuilder builder, MigrationTestItem test, Action<string> writeLine)
	{
		string testOfVersion = $"The test of migration {test.Version} failed";
		string setupPath = test.SetupFileData.RelativePath;

		writeLine($"Setup file: {setupPath}");

		IDbLive deployer = builder.CreateDeployer();

		// two deployments, as two releases: all breaking scripts of the first one have run before the second one. The other state, all
		// versions in one release, is what every new test database has.
		DeployParameters parameters = new() { DeployMigrations = true, DeployCode = false };

		try
		{
			await deployer.DeployAsync(parameters with { DeployBreaking = true, UpToMigrationVersion = test.Version - 1 }).ConfigureAwait(false);
		}
		catch (Exception ex)
		{
			return Failed(
				$"{testOfVersion} before its data: the migrations of the earlier versions, then their breaking scripts, without the code of the project.",
				ex.Message,
				ex
			);
		}

		try
		{
			await InsertDataAsync(builder, test).ConfigureAwait(false);
		}
		catch (Exception ex)
		{
			return Failed(
				$"{testOfVersion} at its data, '{setupPath}'. The file runs before the migration, in the schema of the earlier versions with their breaking scripts.",
				ex.GetSqlErrorOrMessage() + await DescribeTablesAsync(builder, test).ConfigureAwait(false),
				ex
			);
		}

		try
		{
			// its breaking script does not run: a check can test the sync trigger that the script drops.
			await deployer.DeployAsync(parameters with { DeployBreaking = false, UpToMigrationVersion = test.Version }).ConfigureAwait(false);
		}
		catch (Exception ex)
		{
			return Failed(
				$"{testOfVersion} at the migration, on the data of '{setupPath}'. The breaking scripts of the earlier versions had run: a migration works both with them and without them.",
				ex.Message,
				ex
			);
		}

		TestRunResult result = await builder.GetRequiredService<IUnitTestItemRunner>()
			.RunTestAsync(new TestItem { Name = test.Name, FileData = test.FileData })
			.ConfigureAwait(false);

		if (!result.IsSuccess)
		{
			string step = $"{testOfVersion} at the check, '{test.FileData.RelativePath}', after the migration.";
			result.ErrorMessage = $"{step}{Environment.NewLine}{result.ErrorMessage}";
			result.Output = $"{step}{Environment.NewLine}{result.Output}";
		}

		return result;
	}

	/// <summary>
	/// The data in a transaction of its own, as <c>setup.test.sql</c> has, but committed: the migration finds it as production data.
	/// </summary>
	private static async Task InsertDataAsync(DbLiveBuilder builder, MigrationTestItem test)
	{
		DbLiveSettings settings = await builder.GetRequiredService<ISettingsAccessor>().GetProjectSettingsAsync().ConfigureAwait(false);

		// the script gets UnitTestItemTimeout, its transaction twice that: the timeout of the script comes first.
		TransactionTimeout transactionTimeout = new(
			UnitTestItemRunner.Twice(settings.UnitTestItemTimeout),
			"The transaction of the test data",
			$"twice {nameof(DbLiveSettings.UnitTestItemTimeout)}"
		);

		await builder.GetRequiredService<ITransactionRunner>().ExecuteWithinTransactionAsync(
			needTransaction: true,
			settings.TestsTransactionIsolationLevel,
			transactionTimeout,
			() => builder.GetRequiredService<IDbLiveDA>().ExecuteTestSetupAsync(
				test.SetupFileData.Content,
				settings.TestsTransactionIsolationLevel,
				settings.UnitTestItemTimeout
			)
		).ConfigureAwait(false);
	}

	private static async Task<string> DescribeTablesAsync(DbLiveBuilder builder, MigrationTestItem test)
	{
		try
		{
			SchemaSnapshot snapshot = await builder.GetRequiredService<IDbLiveDA>().GetSchemaSnapshotAsync().ConfigureAwait(false);
			return $"{Environment.NewLine}{NamedTables.Describe(snapshot, test.SetupFileData.Content)}";
		}
		catch (Exception)
		{
			// only a help for the error of the data, which stays the result of the test.
			return "";
		}
	}

	private static TestRunResult Failed(string step, string error, Exception exception)
	{
		string message = $"{step}{Environment.NewLine}{error}";
		return new TestRunResult { IsSuccess = false, ErrorMessage = message, Output = message, Exception = exception };
	}

	private async Task DropDatabaseAsync(DbLiveBuilder builder, Action<string> writeLine, bool testPassed)
	{
		if (!dropDatabase)
		{
			writeLine($"The database of the test was not dropped: {GetDatabaseName(GetConnectionString(builder))}");
			return;
		}

		try
		{
			await DbLiveTestDatabase.DropDatabaseAsync(builder).ConfigureAwait(false);
		}
		// the error of the test is the result: an error of the drop does not replace it.
		catch (Exception ex) when (!testPassed)
		{
			writeLine($"The database was not dropped after the failed test: {ex}");
		}
	}

	private static string GetConnectionString(DbLiveBuilder builder) => builder.GetRequiredService<IDbLiveDbConnection>().ConnectionString;

	// the name only: the connection string has the password.
	private static string GetDatabaseName(string connectionString)
	{
		DbConnectionStringBuilder builder = new() { ConnectionString = connectionString };

		return builder.TryGetValue("Database", out object? name) || builder.TryGetValue("Initial Catalog", out name)
			? name.ToString() ?? ""
			: "";
	}
}
