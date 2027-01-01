namespace DbLive.Adapter;

/// <summary>
/// The error that the server raised in the script of a SQL test, for a test that expects one (<c>expect</c>). Only an error of the
/// server: a timeout, a broken connection and a value that the provider cannot read have none.
/// </summary>
internal sealed record SqlTestError
{
	/// <summary>
	/// The text of the error as the server gives it, without what the provider adds to the message of its exception. When SQL Server
	/// raises several errors, the first one.
	/// </summary>
	public required string Message { get; init; }

	/// <summary>The number of the error on SQL Server, its SQLSTATE on PostgreSQL.</summary>
	public required string Code { get; init; }

	/// <summary>
	/// The part of <see cref="Message"/> to state in a test: the name of the violated constraint, or the text. Without what differs from
	/// one test database or run to the next: the name of the database, the end of a constraint name that SQL Server generated, the number of
	/// a temporary table.
	/// </summary>
	public required string TextToExpect { get; init; }

	/// <summary>
	/// The error comes from the call in the test, before the code under test ran: a wrong name, a wrong or missing parameter, a value of
	/// a wrong type. Not certain: a statement of the test can raise the same error on purpose.
	/// </summary>
	public required bool IsErrorOfCall { get; init; }

	/// <summary>The result sets that the script returned before the error.</summary>
	public required IReadOnlyList<SqlResult> ResultsBeforeError { get; init; }

	/// <summary>
	/// The text of an error without the name of the test database, for <see cref="TextToExpect"/>: the longest part around the name, or the
	/// text when it does not have the name.
	/// </summary>
	public static string WithoutDatabaseName(string message, string database) =>
		database == ""
			? message
			: message.Split(database, StringSplitOptions.TrimEntries).MaxBy(part => part.Length)!;
}
