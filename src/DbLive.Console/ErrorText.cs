using DbLive.Common;
using System.Data.Common;

namespace DbLive.Tool;

/// <summary>
/// An error for the console: what to correct, without the stack trace of an error that is not a bug of the tool.
/// </summary>
internal static class ErrorText
{
	public static string Of(Exception ex) => ex switch
	{
		// the deployment of a test database failed, and so did its drop.
		AggregateException both when both.GetType() == typeof(AggregateException) =>
			string.Join(Environment.NewLine, both.InnerExceptions.Select(Of)),

		// the messages of DbLive name the file and have the error of the server.
		_ when ex.GetType().Assembly.GetName().Name!.StartsWith(nameof(DbLive), StringComparison.Ordinal) => ex.GetSqlErrorOrMessage(),

		// the server cannot be reached or refuses the login: the cause is often only in the inner exception.
		DbException => string.Join(Environment.NewLine, Chain(ex).Select(error => error.Message).Distinct()),

		// DbLive throws it for a setting of the connection string that it does not work with, and says which one.
		NotSupportedException => ex.Message,

		// a script that the tool may not read: the message has its path.
		UnauthorizedAccessException or IOException => ex.Message,

		_ => ex.ToString()
	};

	private static IEnumerable<Exception> Chain(Exception ex)
	{
		for (Exception? current = ex; current is not null; current = current.InnerException)
		{
			yield return current;
		}
	}
}
