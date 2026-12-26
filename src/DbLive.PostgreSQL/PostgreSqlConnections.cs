using DbLive.Common;
using System.Collections.Concurrent;
using System.Data;
using System.Transactions;

namespace DbLive.PostgreSQL;

/// <summary>
/// The connections of <see cref="PostgreSqlDA"/>, with the connection string of the user as it is, so that DbLive and the user share one
/// pool: <c>NpgsqlConnection.ClearPool</c> of the user reaches the connections of DbLive too.
/// <para>
/// All calls in one transaction get one open connection. Its scripts share the session (temporary tables, <c>SET</c>, the savepoint of a
/// code file), and Npgsql 11 resets the session at each close of a pooled connection, also inside the transaction (npgsql/npgsql#6424).
/// A second connection opened while the first one is open would get a session of its own, and the commit would fail with <c>55000</c>.
/// So every call in a transaction must take its connection here.
/// </para>
/// </summary>
internal sealed class PostgreSqlConnections(IDbLiveDbConnection _cnn)
{
	// by the transaction: SQL tests run in parallel, each in a transaction of its own. The clones of a transaction are equal, and a
	// disposed one still equals them.
	private readonly ConcurrentDictionary<Transaction, NpgsqlConnection> _transactionConnections = [];

	public string ConnectionString => _cnn.ConnectionString;

	/// <summary>
	/// The open connection of the ambient transaction, opened by its first call; without a transaction a new open connection, which the
	/// caller closes with <see cref="ConnectionLease.Dispose"/>.
	/// </summary>
	/// <exception cref="TransactionAbortedException">The transaction is no longer active, for example after its timeout: a command on the
	/// open connection would run outside the transaction and be committed.</exception>
	/// <exception cref="InvalidOperationException">The connection of the transaction is broken. It is not opened again: that would be
	/// another session, without the transaction.</exception>
	public async Task<ConnectionLease> OpenAsync()
	{
		Transaction? transaction = Transaction.Current;

		if (transaction is null) return new ConnectionLease(await OpenNewAsync().ConfigureAwait(false), closeOnDispose: true);

		if (transaction.TransactionInformation.Status != TransactionStatus.Active) throw new TransactionAbortedException();

		if (_transactionConnections.TryGetValue(transaction, out NpgsqlConnection? cnn))
		{
			// Dapper opens a closed connection by itself, so the state is checked here.
			if (!IsOpen(cnn)) throw new InvalidOperationException("The connection of the transaction is broken, and the transaction ended with it.");
		}
		else
		{
			// the calls of one transaction run one after the other, so nobody adds another connection meanwhile.
			cnn = await OpenNewAsync().ConfigureAwait(false);
			_transactionConnections[transaction] = cnn;
		}

		return new ConnectionLease(cnn, closeOnDispose: false);
	}

	/// <summary>
	/// Whether the connection of the ambient transaction is broken: the transaction ended with its session. False when it has none yet.
	/// </summary>
	public bool IsTransactionConnectionBroken() =>
		Transaction.Current is { } transaction
		&& _transactionConnections.TryGetValue(transaction, out NpgsqlConnection? cnn)
		&& !IsOpen(cnn);

	/// <summary>
	/// Closes the connection of the transaction, which gives it back to the pool with a reset of its session. Call it after the
	/// <see cref="TransactionScope"/> is disposed, not in <see cref="Transaction.TransactionCompleted"/>: at a commit Npgsql 10 still has
	/// the connection in the transaction then, and gives it back to the pool without the reset.
	/// </summary>
	public void OnTransactionEnded(Transaction transaction)
	{
		if (!_transactionConnections.TryRemove(transaction, out NpgsqlConnection? cnn)) return;

		try
		{
			cnn.Dispose();
		}
		catch (Exception)
		{
			// the transaction is over: the error would hide the one of the script, or fail a deployment that is committed.
		}
	}

	private static bool IsOpen(NpgsqlConnection cnn) => cnn.State == ConnectionState.Open;

	private async Task<NpgsqlConnection> OpenNewAsync()
	{
		NpgsqlConnection cnn = new(ConnectionString);
		try
		{
			await cnn.OpenAsync().ConfigureAwait(false);
			return cnn;
		}
		catch
		{
			await cnn.DisposeAsync().ConfigureAwait(false);
			throw;
		}
	}
}

/// <summary>
/// An open connection for one call of the data access. <see cref="Dispose"/> closes it, unless it is the connection of a transaction.
/// </summary>
internal readonly struct ConnectionLease(NpgsqlConnection connection, bool closeOnDispose) : IDisposable
{
	public NpgsqlConnection Connection { get; } = connection;

	public void Dispose()
	{
		if (closeOnDispose) Connection.Dispose();
	}
}
