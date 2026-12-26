namespace DbLive.Common;

internal class TransactionRunner(IDbLiveDA _da) : ITransactionRunner
{
	public async Task ExecuteWithinTransactionAsync(
		bool needTransaction,
		TranIsolationLevel isolationLevel,
		TransactionTimeout timeout,
		Func<Task> action
	)
	{
		if (!needTransaction)
		{
			await action().ConfigureAwait(false);
			return;
		}

		// a scope opened in a transaction joins it, and that transaction goes on after the scope.
		bool joinsTransaction = Transaction.Current is not null;

		long started = Stopwatch.GetTimestamp();
		TransactionScope transactionScope = TransactionScopeManager.Create(isolationLevel, timeout.Value);
		// a clone of its own: the scope disposes its transaction, and it is used below also after the Dispose() of the scope.
		using Transaction transaction = Transaction.Current!.Clone();

		try
		{
			// disposed inside the try: a transaction that ended after the action throws TransactionAbortedException there.
			using (transactionScope)
			{
				await action().ConfigureAwait(false);
				transactionScope.Complete();
			}
		}
		catch (Exception ex) when (timeout.IsCauseOf(transaction, started, ex))
		{
			throw timeout.Expired(ex);
		}
		finally
		{
			if (!joinsTransaction) _da.OnTransactionEnded(transaction);
		}
	}
}
