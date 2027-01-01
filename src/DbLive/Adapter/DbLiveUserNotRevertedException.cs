namespace DbLive.Adapter;

/// <summary>
/// SQL Server: a script ran <c>EXECUTE AS</c> and did not go back to its user with <c>REVERT</c>. The server raises no error for it. It
/// kills the session when the pool gives it to the next script, which then fails with an error that does not name the cause. Only the
/// text of the script itself can do it: SQL Server ends an <c>EXECUTE AS</c> of a procedure when the procedure returns. Not thrown for a
/// script that failed: its error may have skipped the <c>REVERT</c>. A caller does not retry such a script: it leaves the user on every run.
/// </summary>
/// <param name="whatStays">What of the script stays in the database.</param>
[ExcludeFromCodeCoverage]
internal sealed class DbLiveUserNotRevertedException(string whatStays)
	: DbLiveSqlException(
		"The script did not go back to its user: it ran EXECUTE AS without REVERT. "
		+ $"SQL Server would end the session when the next script gets it. {whatStays} "
		+ "Add REVERT after the statements that need the other user, in the database where EXECUTE AS ran and without NO REVERT. "
		+ "Or run them with EXEC ('...') AS USER = '...', which goes back by itself, also after an error."
	)
{
}
