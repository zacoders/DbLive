using System.Runtime.CompilerServices;

namespace DbLive.Common;

/// <summary>
/// DbLive does not run in a transaction of the calling code: its transactions are set in <c>settings.json</c> alone. In an outer
/// <see cref="TransactionScope"/> the scopes of DbLive would join that transaction, and nothing that DbLive reports would hold: a
/// deployment that succeeded is not committed yet, the deployment lock is released before the commit, so a second deployment applies the
/// same migrations again, and the rollback of a SQL test aborts the work of the caller (all verified on PostgreSQL).
/// </summary>
internal static class OuterTransaction
{
	/// <summary>
	/// Fails when the caller has a transaction. Call it first, before the first <c>await</c>: a <see cref="TransactionScope"/> without
	/// <see cref="TransactionScopeAsyncFlowOption.Enabled"/> is only seen on the thread that opened it.
	/// </summary>
	/// <param name="method">The public method that the caller called, for the message.</param>
	/// <exception cref="NotSupportedException">There is an ambient transaction.</exception>
	public static void ThrowIfPresent([CallerMemberName] string method = "")
	{
		if (Transaction.Current is null) return;

		throw new NotSupportedException(
			$"{method} was called inside a transaction of the calling code (TransactionScope), which DbLive does not support: "
			+ "DbLive opens and commits its transactions itself, as TransactionWrapLevel in settings.json says. "
			+ $"Call {method} outside the TransactionScope."
		);
	}
}
