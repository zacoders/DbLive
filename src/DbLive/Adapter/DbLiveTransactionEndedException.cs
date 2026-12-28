namespace DbLive.Adapter;

/// <summary>
/// A script ran <c>COMMIT</c> or <c>ROLLBACK</c> and ended the transaction of DbLive that it ran in. No server lets DbLive keep a script
/// from it: the transaction belongs to the session, and the script runs in that session. The data access finds it by the ID of the
/// transaction, read before the script and after it, and rolls back what the script ran after the end; what a <c>COMMIT</c> of the
/// script committed stays. A caller does not retry such a script: it ends the transaction on every run.
/// For a SQL test the runner has a message of its own: on SQL Server what the test wrote after the end of the transaction stays too.
/// </summary>
/// <param name="example">How a script ends the transaction on the provider, for the message.</param>
/// <param name="scriptError">Only for a SQL test and its setup file: the error that the script raised after it ended the transaction,
/// on SQL Server with <c>COMMIT</c>, on PostgreSQL also with <c>ROLLBACK</c>. On SQL Server a rollback before an error is no failure of its
/// own: an error can end the transaction itself.</param>
[ExcludeFromCodeCoverage]
internal sealed class DbLiveTransactionEndedException(string example, DbLiveSqlException? scriptError = null)
	: DbLiveSqlException(
		$"The script ended the transaction that DbLive runs it in: it ran COMMIT or ROLLBACK, {example}. "
		+ "DbLive rolled back what the script ran after that; what a COMMIT of the script committed stays in the database. "
		+ "Remove COMMIT and ROLLBACK from the script. A migration that must commit by itself needs \"TransactionWrapLevel\": \"None\" "
		+ "in its settings file.",
		"",
		scriptError
	)
{
	/// <summary>The error of the script after the end of the transaction, or null when it raised none.</summary>
	public DbLiveSqlException? ScriptError { get; } = scriptError;
}
