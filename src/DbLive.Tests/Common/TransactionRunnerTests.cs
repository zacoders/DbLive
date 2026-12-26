using System.Diagnostics;

namespace DbLive.Tests.Common;

/// <summary>
/// When the timeout of a transaction runs out, System.Transactions aborts it on its timer thread, and the error comes from the next step
/// in the scope. The runner makes it <see cref="ExecutionTimeoutException"/> with that error inside.
/// </summary>
public class TransactionRunnerTests
{
	private static readonly TransactionTimeout ShortTimeout = new(TimeSpan.FromMilliseconds(200), "The deployment", "DeploymentTimeout");

	private static readonly TransactionTimeout LongTimeout = new(TimeSpan.FromMinutes(1), "The deployment", "DeploymentTimeout");

	private readonly IDbLiveDA _da = Substitute.For<IDbLiveDA>();

	private readonly TransactionRunner _runner;

	// the status of the transaction at each call of OnTransactionEnded, and whether its scope was still open.
	private readonly List<(TransactionStatus Status, bool InScope)> _ended = [];

	public TransactionRunnerTests()
	{
		_runner = new TransactionRunner(_da);
		_da.When(da => da.OnTransactionEnded(Arg.Any<Transaction>()))
			.Do(call => _ended.Add((call.Arg<Transaction>().TransactionInformation.Status, Transaction.Current is not null)));
	}

	[Fact]
	public async Task Error_of_a_step_after_the_transaction_timed_out_is_the_timeout_of_the_transaction()
	{
		InvalidOperationException stepError = new("The transaction associated with the current connection has completed but has not been disposed.");

		ExecutionTimeoutException ex = await Assert.ThrowsAsync<ExecutionTimeoutException>(
			() => RunAsync(ShortTimeout, async () =>
			{
				await WaitUntilAbortedAsync();
				throw stepError;
			})
		);

		Assert.Equal("Execution Timeout Expired. The deployment ran longer than its timeout of 00:00:00.2000000 (DeploymentTimeout).", ex.Message);
		Assert.Equal(TimeSpan.FromMilliseconds(200), ex.Timeout);
		Assert.Equal("", ex.SqlError);
		Assert.Same(stepError, ex.InnerException);
	}

	[Fact]
	public async Task Transaction_that_timed_out_after_its_last_step_is_the_timeout_of_the_transaction()
	{
		ExecutionTimeoutException ex = await Assert.ThrowsAsync<ExecutionTimeoutException>(
			() => RunAsync(new TransactionTimeout(TimeSpan.FromMilliseconds(200), "The self-deployment of DbLive"), WaitUntilAbortedAsync)
		);

		Assert.Equal("Execution Timeout Expired. The self-deployment of DbLive ran longer than its timeout of 00:00:00.2000000.", ex.Message);
		_ = Assert.IsType<TransactionAbortedException>(ex.InnerException);
	}

	[Fact]
	public async Task Timeout_of_a_script_stays_the_timeout_of_the_script()
	{
		MigrationDeploymentException fileError = new("Error deploying 001.migration.sql file.", new ExecutionTimeoutException(TimeSpan.FromMilliseconds(200)));

		MigrationDeploymentException ex = await Assert.ThrowsAsync<MigrationDeploymentException>(
			() => RunAsync(ShortTimeout, async () =>
			{
				await WaitUntilAbortedAsync();
				throw fileError;
			})
		);

		Assert.Same(fileError, ex);
	}

	[Fact]
	public async Task Error_in_a_transaction_that_did_not_time_out_stays_as_it_is()
	{
		InvalidOperationException stepError = new("step failed");

		InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
			() => RunAsync(LongTimeout, () => throw stepError)
		);

		Assert.Same(stepError, ex);
	}

	[Fact]
	public async Task Transaction_aborted_before_its_timeout_is_not_a_timeout()
	{
		// an outer transaction with a shorter timeout stands for any earlier abort. DbLive itself rejects one (OuterTransaction).
		using TransactionScope outerScope = TransactionScopeManager.Create(TranIsolationLevel.ReadCommitted, TimeSpan.FromMilliseconds(200));
		InvalidOperationException stepError = new("step failed");

		InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
			() => RunAsync(LongTimeout, async () =>
			{
				await WaitUntilAbortedAsync();
				throw stepError;
			})
		);

		Assert.Same(stepError, ex);
	}

	[Fact]
	public async Task Data_access_is_told_once_after_the_scope_that_the_transaction_ended()
	{
		await RunAsync(LongTimeout, () =>
		{
			Assert.Empty(_ended);
			return Task.CompletedTask;
		});

		Assert.Equal([(TransactionStatus.Committed, false)], _ended);
	}

	[Fact]
	public async Task Data_access_is_told_that_the_transaction_ended_after_an_error()
	{
		InvalidOperationException stepError = new("step failed");

		InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(LongTimeout, () => throw stepError));

		Assert.Same(stepError, ex);
		Assert.Equal([(TransactionStatus.Aborted, false)], _ended);
	}

	[Fact]
	public async Task Data_access_is_told_that_the_transaction_ended_after_its_timeout()
	{
		_ = await Assert.ThrowsAsync<ExecutionTimeoutException>(() => RunAsync(ShortTimeout, WaitUntilAbortedAsync));

		Assert.Equal([(TransactionStatus.Aborted, false)], _ended);
	}

	[Fact]
	public async Task Data_access_is_not_told_about_a_transaction_that_was_there_before()
	{
		using (TransactionScope outerScope = TransactionScopeManager.Create())
		{
			await RunAsync(LongTimeout, () => Task.CompletedTask);
			outerScope.Complete();
		}

		Assert.Empty(_ended);
	}

	[Fact]
	public async Task Data_access_is_not_told_without_a_transaction()
	{
		await _runner.ExecuteWithinTransactionAsync(false, TranIsolationLevel.ReadCommitted, LongTimeout, () => Task.CompletedTask);

		Assert.Empty(_ended);
	}

	private Task RunAsync(TransactionTimeout timeout, Func<Task> action)
		=> _runner.ExecuteWithinTransactionAsync(true, TranIsolationLevel.ReadCommitted, timeout, action);

	/// <summary>
	/// Waits until System.Transactions aborts the ambient transaction at its timeout: on its timer thread, up to about a second late.
	/// </summary>
	internal static async Task WaitUntilAbortedAsync()
	{
		Transaction transaction = Transaction.Current!;
		Stopwatch stopwatch = Stopwatch.StartNew();

		while (transaction.TransactionInformation.Status != TransactionStatus.Aborted)
		{
			Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10), "The transaction did not time out.");
			await Task.Delay(20);
		}
	}
}
