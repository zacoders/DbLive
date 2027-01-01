using DbLive.Deployers.Testing;
using System.Text.RegularExpressions;

namespace DbLive.Adapter;

/// <summary>
/// The first column of a result set that only a SQL test has: <c>assert</c> or <c>expect</c>. Every test returns one, and no other script
/// has a reason to, so a deployed script that does is a test under a wrong name (<c>Code/get_user_test.sql</c>), which its name does not
/// show: <c>get_blood_test.sql</c> can be a function.
/// </summary>
internal static partial class SqlTestColumn
{
	/// <summary>
	/// Whether the script can return such a column, by its text: the name of a column is a word of the script that selects it. Only the
	/// result sets of the script decide: the word can also be in a comment or in the body of a procedure. A script without the word runs
	/// with <c>ExecuteNonQueryAsync</c>. A column that a called procedure or function names is not found.
	/// </summary>
	public static bool CanBeIn(string sql) => WordRegex().IsMatch(sql);

	public static bool IsName(string columnName) =>
		columnName.Equals("assert", StringComparison.OrdinalIgnoreCase)
		|| columnName.Equals(ExpectedError.ColumnName, StringComparison.OrdinalIgnoreCase);

	[GeneratedRegex(@"\b(?:assert|expect)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex WordRegex();
}
