
namespace DbLive.Testing;

/// <summary>
/// Runs the SQL tests of the project in a deployed database: <see cref="DbLiveTestDatabase.Tester"/> in a new one that is dropped at the
/// end, the tester of <see cref="DbLiveBuilder.CreateTester"/> in the database of the connection string.
/// <para>
/// Run the tests only in a temporary database, not in a local, a QA or a production one that stays: a test is rolled back, but rows that
/// the code under test commits stay for good.
/// </para>
/// </summary>
public interface IDbLiveTester
{
	/// <summary>
	/// Runs all SQL tests of the project, one at a time, and logs the result of each.
	/// With <c>NumberOfThreadsForTestsRun</c> of <c>settings.json</c> above 1 they run in parallel. A test that changes database objects
	/// (<c>create</c>, <c>alter</c>, <c>drop</c>, <c>truncate</c> in the test or in its <c>setup.test.sql</c>) then runs after the others,
	/// alone, so no other test sees the changed objects. A test that fails in parallel runs once more, alone, and the second result counts:
	/// such tests can fail because of each other, for example with a deadlock.
	/// Writes nothing to the <c>dblive</c> tables. Does not deploy, and is not part of a deployment: a production deployer does not call it.
	/// Call it in a temporary database only, as <see cref="DbLiveDeploymentTest"/> does.
	/// <para>
	/// Does not run the tests of the migrations (<c>Migrations/007.phones-moved.test.sql</c>), and logs how many there are: each needs a
	/// new database, and this method works on a deployed one. <c>[SqlFact]</c> runs them.
	/// </para>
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
	/// <para>
	/// A test of a migration (<c>Migrations/007.phones-moved.test.sql</c>) runs in a new database: the migrations and the breaking
	/// scripts of the earlier versions, <c>007.setup.test.sql</c>, migration 7, then the test. Only the tester of a
	/// <see cref="DbLiveTestDatabase"/> can run it.
	/// </para>
	/// </summary>
	/// <param name="writeLine">Gets the output of the test: the path of its <c>setup.test.sql</c>, when it has one, then
	/// <c>Success</c> or why the test failed. The result sets of the test are not written.</param>
	/// <param name="relativePath">The relative path of the test file in the project: <c>Tests/user-name-is-required.sql</c>.
	/// Ignoring case; <c>\</c> is taken as <c>/</c>.</param>
	/// <returns>The result. A failed test is a result, not an exception.</returns>
	/// <exception cref="NotSupportedException">Called inside a <c>TransactionScope</c> of the calling code. Or the test is a test of a
	/// migration, and this tester is the one of a <see cref="DbLiveBuilder"/>, not of a <see cref="DbLiveTestDatabase"/>.</exception>
	/// <exception cref="InvalidOperationException">A test of a migration did not run: the fixture builder gave no new database for it.</exception>
	/// <exception cref="KeyNotFoundException">The project has no test with <paramref name="relativePath"/>. The message names the path.</exception>
	Task<TestRunResult> RunTestAsync(Action<string> writeLine, string relativePath);
}
