namespace DbLive.Adapter;

/// <summary>
/// A deployed script returned the result set of a SQL test (<see cref="SqlTestColumn"/>): it is a test under a wrong name. Deployed, it
/// would leave its rows in the database, and nothing would say that the test never runs. A caller does not retry such a script: it returns
/// the result set on every run.
/// </summary>
/// <param name="columnName">The first column of the result set, as the script names it.</param>
/// <param name="scriptError">The error that the script raised after the result set, for example the one that a test with <c>expect</c>
/// expects. Null when it raised none.</param>
[ExcludeFromCodeCoverage]
internal sealed class DbLiveTestDeployedException(string columnName, Exception? scriptError = null)
	: DbLiveSqlException(
		$"The script is a SQL test: it returns a result set whose first column is '{columnName}'. DbLive does not deploy tests. "
		+ "Name the file '<name>.test.sql', or move it to the Tests folder, where a test can have any name. "
		+ "If it is not a test, give the column another name. "
		+ "What the script committed stays in the database, if it ran without a transaction of DbLive.",
		"",
		scriptError
	)
{
}
