namespace DbLive.Adapter;

/// <summary>
/// SQL Server: a script left <c>SHOWPLAN_XML</c>, <c>SHOWPLAN_ALL</c> or <c>SHOWPLAN_TEXT</c> on. The server returns the query plans of
/// the statements after it and does not run them, without an error: the deployment would succeed without them. The setting is for a look
/// at a plan by hand, a script has no use for it. Not for <c>NOEXEC</c>, a known way to skip the rest of a script. A caller does not
/// retry such a script: it leaves the setting on in every run.
/// </summary>
/// <param name="whatStays">What of the script stays in the database.</param>
[ExcludeFromCodeCoverage]
internal sealed class DbLiveShowPlanLeftOnException(string whatStays)
	: DbLiveSqlException(
		"The script left SHOWPLAN on: after SET SHOWPLAN_XML, SHOWPLAN_ALL or SHOWPLAN_TEXT SQL Server returns the query plans "
		+ $"of the statements and does not run them. {whatStays} Remove the SET SHOWPLAN statement from the script and run it again."
	)
{
}
