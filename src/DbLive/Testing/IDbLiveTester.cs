
namespace DbLive.Testing;

/// <summary>
/// Runs the SQL tests of the project against a deployed database. Created by <see cref="DbLiveBuilder.CreateTester"/>.
/// </summary>
public interface IDbLiveTester
{
	/// <summary>
	/// Runs all SQL tests of the project, one at a time, and logs the result of each.
	/// With <c>NumberOfThreadsForTestsRun</c> of <c>settings.json</c> above 1 they run in parallel. A test that changes database objects
	/// (<c>create</c>, <c>alter</c>, <c>drop</c>, <c>truncate</c> in the test or in its <c>setup.test.sql</c>) then runs after the others,
	/// alone, so no other test sees the changed objects. A test that fails in parallel runs once more, alone, and the second result counts:
	/// such tests can fail because of each other, for example with a deadlock.
	/// Writes nothing to the <c>dblive</c> tables. Not part of a deployment: a production deployer does not call it.
	/// </summary>
	/// <exception cref="UnitTestsFailedException">A test failed. All tests run first.</exception>
	/// <exception cref="NotSupportedException">Called inside a <c>TransactionScope</c> of the calling code. Or the connection string sets
	/// <c>Enlist=False</c>, or on SQL Server <c>Pooling=False</c> or <c>MultipleActiveResultSets=True</c>.
	/// Checked before connecting.</exception>
	/// <exception cref="DatabaseNotFoundException">The database does not exist.</exception>
	/// <exception cref="DatabaseNotDeployedException">The database has no DbLive tables.</exception>
	/// <exception cref="DatabaseRequiresNewerDbLiveException">A newer DbLive has deployed the database and changed its tables in a way this one cannot read.</exception>
	/// <exception cref="ProjectIdMismatchException">The settings have a ProjectId and the database has another one or none.</exception>
	/// <exception cref="NotSupportedTransactionIsolationLevelException">The provider does not support an isolation level of <c>settings.json</c>.</exception>
	Task RunAllTestsAsync();

	/// <summary>
	/// Runs one SQL test, the way <c>[SqlFact]</c> does. Does not check the database and does not save the result.
	/// </summary>
	/// <param name="writeLine">Gets the output of the test: the path of its <c>setup.test.sql</c>, when it has one, then
	/// <c>Success</c> or why the test failed. The result sets of the test are not written.</param>
	/// <param name="relativePath">The relative path of the test file in the project: <c>Tests/user-name-is-required.sql</c>.
	/// Ignoring case; <c>\</c> is taken as <c>/</c>.</param>
	/// <returns>The result. A failed test is a result, not an exception.</returns>
	/// <exception cref="NotSupportedException">Called inside a <c>TransactionScope</c> of the calling code.</exception>
	/// <exception cref="KeyNotFoundException">The project has no test with <paramref name="relativePath"/>. The message names the path.</exception>
	Task<TestRunResult> RunTestAsync(Action<string> writeLine, string relativePath);
}
