namespace DbLive.Testing;

/// <summary>
/// The tester of <see cref="DbLiveTestDatabase"/>: it runs the SQL tests in that database, as the tester of a <see cref="DbLiveBuilder"/>
/// does, and a test of a migration in one more database of the same fixture builder, which only a test database has.
/// </summary>
internal sealed class TestDatabaseTester(
		IDbLiveTester _tester,
		// from the builder at the first test: the project is read then, not when the database is deployed.
		Func<IDbLiveProject> _getProject,
		MigrationTestRunner _migrationTestRunner
	) : IDbLiveTester
{
	/// <summary>
	/// Without the tests of the migrations, as everywhere: they are test cases of a test framework.
	/// </summary>
	public Task RunAllTestsAsync() => _tester.RunAllTestsAsync();

	public async Task<TestRunResult> RunTestAsync(Action<string> writeLine, string relativePath)
	{
		OuterTransaction.ThrowIfPresent();

		MigrationTestItem? migrationTest = await _getProject().FindMigrationTestAsync(relativePath).ConfigureAwait(false);

		if (migrationTest is null)
		{
			return await _tester.RunTestAsync(writeLine, relativePath).ConfigureAwait(false);
		}

		TestRunResult result = await _migrationTestRunner.RunTestAsync(migrationTest, writeLine).ConfigureAwait(false);

		writeLine(result.Output);

		return result;
	}
}
