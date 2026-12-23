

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

		TestsRunResults runResults = new();
		ConcurrentBag<string> failedTests = [];
		ConcurrentBag<TestItem> testsToRunAgain = [];

		var parallelOptions = new ParallelOptions
		{
			MaxDegreeOfParallelism = Math.Max(1, projectSettings.NumberOfThreadsForTestsRun)
		};

		bool testsRunInParallel = parallelOptions.MaxDegreeOfParallelism > 1 && tests.Count > 1;

		await Parallel.ForEachAsync(tests, parallelOptions, async (test, ct) =>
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

		// Tests that run in parallel in one database can fail only because of each other: a deadlock, a wait for a lock until the timeout,
		// on SQL Server also a procedure that another test has replaced. Not told apart by the error, because there may be none: the test
		// gets the result of the replaced procedure, or the code under test catches the deadlock. A test that passes alone has passed.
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
