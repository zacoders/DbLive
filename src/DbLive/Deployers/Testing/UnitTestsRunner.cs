

namespace DbLive.Deployers.Testing;

internal class UnitTestsRunner(
		ILogger _logger,
		IDbLiveProject _project,
		IUnitTestItemRunner _unitTestItemRunner,
		ISettingsAccessor settingsAccessor
	) : IUnitTestsRunner
{
	private readonly ILogger _logger = _logger.ForContext(typeof(UnitTestsRunner));

	public async Task RunAllTestsAsync()
	{
		DbLiveSettings projectSettings = await settingsAccessor.GetProjectSettingsAsync().ConfigureAwait(false);

		_logger.Information("Running Tests.");

		IReadOnlyCollection<TestItem> tests = await _project.GetTestsAsync().ConfigureAwait(false);
		IReadOnlyList<MigrationTestItem> migrationTests = await _project.GetMigrationTestsAsync().ConfigureAwait(false);

		if (migrationTests.Count > 0)
		{
			_logger.Information(
				"The tests of the migrations are not run here: {MigrationTestsCount}. Each needs a new database: [SqlFact] runs them.",
				migrationTests.Count
			);
		}

		TestsRunResults runResults = new();
		ConcurrentBag<string> failedTests = [];
		ConcurrentBag<TestItem> testsToRunAgain = [];

		var parallelOptions = new ParallelOptions
		{
			MaxDegreeOfParallelism = Math.Max(1, projectSettings.NumberOfThreadsForTestsRun)
		};

		// one thread: every test runs alone anyway, in the order of the project.
		bool severalThreads = parallelOptions.MaxDegreeOfParallelism > 1;
		ILookup<bool, TestItem> testsByRunAlone = tests.ToLookup(test => severalThreads && SchemaChangeDetector.ChangesObjects(test));
		TestItem[] otherTests = [.. testsByRunAlone[false]];
		TestItem[] testsThatChangeObjects = [.. testsByRunAlone[true]];

		bool testsRunInParallel = severalThreads && otherTests.Length > 1;

		await Parallel.ForEachAsync(otherTests, parallelOptions, async (test, ct) =>
		{
			ct.ThrowIfCancellationRequested();

			TestRunResult testResult = await _unitTestItemRunner.RunTestAsync(test).ConfigureAwait(false);

			if (testsRunInParallel && !testResult.IsSuccess)
			{
				testsToRunAgain.Add(test);

				// logged here and not only when the second run passes: the second error may be another one, for example a duplicate key
				// after a test that committed its rows.
				_logger.Warning(testResult.Exception, "FAILED in parallel with other tests, will run again alone: {filePath}. Error Message: {errorMessage}", test.FileData.RelativePath, testResult.ErrorMessage);
				return;
			}

			AddResult(test, testResult);
		}).ConfigureAwait(false);

		// never next to another test, which could see the changed objects and pass or fail because of them.
		if (testsThatChangeObjects.Length > 0)
		{
			_logger.Information("Running the tests that change database objects, one at a time: {TestsCount}.", testsThatChangeObjects.Length);
		}

		foreach (TestItem test in testsThatChangeObjects)
		{
			AddResult(test, await _unitTestItemRunner.RunTestAsync(test).ConfigureAwait(false));
		}

		// Tests that run in parallel in one database can fail only because of each other: a deadlock, a wait for a lock until the timeout.
		// Not told apart by the error: the code under test can catch the deadlock and fail the test in another way.
		// A test that passes alone has passed.
		int passedAloneCount = 0;
		foreach (TestItem test in testsToRunAgain.OrderBy(t => t.FileData.RelativePath, StringComparer.Ordinal))
		{
			TestRunResult testResult = await _unitTestItemRunner.RunTestAsync(test).ConfigureAwait(false);

			if (testResult.IsSuccess)
			{
				passedAloneCount++;
			}

			AddResult(test, testResult);
		}

		_logger.Information("Tests Run Result> Passed: {PassedCount}, Failed: {FailedCount}.",
			runResults.PassedCount, runResults.FailedCount);

		if (passedAloneCount > 0)
		{
			_logger.Warning("Tests that failed in parallel with other tests and passed alone: {PassedAloneCount}. Their errors are in the warnings above.", passedAloneCount);
		}

		if (runResults.FailedCount > 0)
		{
			throw new UnitTestsFailedException(
				runResults.FailedCount,
				runResults.Total,
				[.. failedTests.Order(StringComparer.Ordinal)]
			);
		}

		void AddResult(TestItem test, TestRunResult testResult)
		{
			// by the relative path, not the file name: tests of different folders may have the same name.
			if (testResult.IsSuccess)
			{
				runResults.IncremenPassed();
				_logger.Information("PASSED: {filePath}", test.FileData.RelativePath);
			}
			else
			{
				runResults.IncremenFailed();
				failedTests.Add(test.FileData.RelativePath);
				_logger.Error(testResult.Exception, "FAILED: {filePath}. Error Message: {errorMessage}", test.FileData.RelativePath, testResult.ErrorMessage);
			}
		}
	}
}
