namespace DbLive.Deployers.Testing;

internal class UnitTestItemRunner(
		IDbLiveDA _da,
		ITimeProvider _timeProvider,
		IUnitTestResultChecker _unitTestResultChecker,
		ISettingsAccessor _projectSettingsAccessor
	) : IUnitTestItemRunner
{
	internal const string TransactionEndedMessage =
		"The transaction of the test ended before the test did: the test, its setup.test.sql or the code they call ran ROLLBACK or COMMIT, "
		+ "for example a CATCH block with 'if @@trancount > 0 rollback' on SQL Server, or COMMIT in the test on PostgreSQL. "
		+ "What a COMMIT committed stays in the database, and on SQL Server also what the test or the code it calls wrote after the end of the transaction. "
		+ "Code called inside a transaction must not end it: on an error it rolls back to a savepoint of its own (save transaction).";

	internal const string TransactionCommittedMessage =
		"The transaction of the test ended before the test did: the test, its setup.test.sql or the code they call ran COMMIT, "
		+ "on PostgreSQL COMMIT or ROLLBACK, and then came the error below. "
		+ "For example a procedure with 'if @@trancount > 0 commit' on SQL Server, or COMMIT in the test. "
		+ "What was committed stays in the database, where other tests see it, "
		+ "and on SQL Server also what the test or the code it calls wrote after the end of the transaction. "
		+ "Code called inside a transaction commits only a transaction that it began itself.";

	internal const string TransactionLeftOpenMessage =
		"The test left a transaction open: the test, its setup.test.sql or the code they call ran BEGIN TRANSACTION without COMMIT, "
		+ "for example a procedure that returns between them, which SQL Server fails with Msg 266, also when an application calls it. "
		+ "DbLive rolled back the transaction of the test. Code that begins a transaction commits it on every path before it returns.";

	internal const string CaughtUncommittableErrorMessage =
		"The test, its setup.test.sql or the code they call caught an error after which SQL Server allows only a rollback of the whole transaction: "
		+ "any run-time error with XACT_ABORT ON, or a failed conversion. "
		+ "Do not catch it, let it reach the caller: an error log belongs in the application. "
		+ $"A test states the error before the act: {ExpectedError.Example};";

	public async Task<TestRunResult> RunTestAsync(TestItem test)
	{
		DbLiveSettings projectSettings = await _projectSettingsAccessor.GetProjectSettingsAsync().ConfigureAwait(false);

		TestRunResult result = new()
		{
			IsSuccess = false,
			StartedUtc = _timeProvider.UtcNow()
		};

		bool setupFileDeployed = false;
		IStopWatch stopWatch = _timeProvider.StartNewStopwatch();
		TranIsolationLevel testsIsolationLevel = projectSettings.TestsTransactionIsolationLevel;
		// setup.test.sql and the test get UnitTestItemTimeout each; their transaction twice that, so that it does not cut the two together.
		TransactionTimeout transactionTimeout = new(
			Twice(projectSettings.UnitTestItemTimeout),
			"The transaction of the test",
			$"twice {nameof(DbLiveSettings.UnitTestItemTimeout)}"
		);
		// a scope opened in a transaction joins it, and that transaction goes on after the scope.
		bool joinsTransaction = Transaction.Current is not null;
		Transaction? transaction = null;
		try
		{
			long transactionStarted = Stopwatch.GetTimestamp();
			using TransactionScope _transactionScope = TransactionScopeManager.Create(testsIsolationLevel, transactionTimeout.Value);
			transaction = Transaction.Current!.Clone();

			try
			{
				if (test.SetupFileData is not null)
				{
					await _da.ExecuteTestSetupAsync(
						test.SetupFileData.Content,
						testsIsolationLevel,
						projectSettings.UnitTestItemTimeout
					).ConfigureAwait(false);
					setupFileDeployed = true;
				}

				List<SqlResult> results = await _da.ExecuteQueryMultipleAsync(
					test.FileData.Content,
					testsIsolationLevel,
					projectSettings.UnitTestItemTimeout
				).ConfigureAwait(false);

				// no check of the transaction here: the data access fails setup.test.sql and the test when they end it or leave one open (the
				// exceptions below), and when it timed out or its connection broke.
				SetResult(result, _unitTestResultChecker.ValidateTestResult(results));

				_transactionScope.Dispose(); //canceling transaction
			}
			catch (Exception ex) when (transactionTimeout.IsCauseOf(transaction, transactionStarted, ex))
			{
				throw transactionTimeout.Expired(ex);
			}
			// the error of the test file, not of setup.test.sql, which has no TestError. The transaction is not checked after an expected
			// error: the error may have rolled it back (SQL Server) or aborted it (PostgreSQL), and the scope rolls back the rest. A test
			// that committed it before the error, on PostgreSQL also one that rolled it back, does not come here: the data access throws
			// DbLiveTransactionEndedException.
			catch (DbLiveSqlException ex) when (ex.TestError is not null)
			{
				ValidationResult? errorResult = _unitTestResultChecker.ValidateTestError(ex, _da.Provider);
				if (errorResult is null) throw;

				SetResult(result, errorResult);
				result.Exception = errorResult.IsValid ? null : ex;
			}
		}
		catch (DbLiveTransactionEndedException ex)
		{
			// the message of the data access speaks of a script; this one of the test, its setup.test.sql and the code they call.
			string errorMessage = ex.ScriptError is null
				? TransactionEndedMessage
				: WithSetupFile(ex.ScriptError.WithSqlErrorOrMessage(TransactionCommittedMessage));
			result.Output = errorMessage;
			result.ErrorMessage = errorMessage;
			result.Exception = ex.ScriptError;
		}
		catch (DbLiveTransactionLeftOpenException ex)
		{
			string errorMessage = ex.ScriptError?.WithSqlErrorOrMessage(TransactionLeftOpenMessage) ?? TransactionLeftOpenMessage;
			result.Output = errorMessage;
			result.ErrorMessage = errorMessage;
			result.Exception = ex.ScriptError;
		}
		catch (Exception ex)
		{
			string errorMessage = WithSetupFile(ex is DbLiveSqlException { CaughtUncommittableError: true }
				? ex.WithSqlErrorOrMessage(CaughtUncommittableErrorMessage)
				: ex.Message);

			result.IsSuccess = false;
			result.ErrorMessage = errorMessage;
			result.Output = "ERROR: " + errorMessage + Environment.NewLine + result.Output;
			result.Exception = ex;
		}
		finally
		{
			// here the scope is disposed.
			if (transaction is not null)
			{
				if (!joinsTransaction) _da.OnTransactionEnded(transaction);
				transaction.Dispose();
			}

			stopWatch.Stop();
			result.ExecutionTimeMs = stopWatch.ElapsedMilliseconds;
			result.CompletedUtc = _timeProvider.UtcNow();
		}

		return result;

		// ErrorMessage is what [SqlFact] fails with and RunAllTestsAsync logs: it names setup.test.sql when that failed,
		// also when it ran out of time, otherwise the error reads as one of the test file.
		string WithSetupFile(string errorMessage) => test.SetupFileData is not null && !setupFileDeployed
			? $"Setup file error ({test.SetupFileData.RelativePath}): {errorMessage}"
			: errorMessage;
	}

	private static void SetResult(TestRunResult result, ValidationResult validationResult)
	{
		result.IsSuccess = validationResult.IsValid;
		result.ErrorMessage = validationResult.IsValid ? null : validationResult.Output;
		result.Output = validationResult.IsValid ? "Success" : validationResult.Output;
	}

	// settings.json takes a time span up to TimeSpan.MaxValue ("10675199.00:00:00" meant as no limit), and twice more than half of it
	// overflows. Integer ticks: TimeSpan * 2 goes through double, which rounds near the limit. 00:00:00, no limit, stays 00:00:00.
	internal static TimeSpan Twice(TimeSpan timeout) =>
		timeout.Ticks > TimeSpan.MaxValue.Ticks / 2 ? TimeSpan.MaxValue : TimeSpan.FromTicks(timeout.Ticks * 2);
}
