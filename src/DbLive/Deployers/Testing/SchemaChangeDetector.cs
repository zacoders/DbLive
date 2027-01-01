using System.Text.RegularExpressions;

namespace DbLive.Deployers.Testing;

/// <summary>
/// Finds the SQL tests that change database objects, in the test or in its <c>setup.test.sql</c>. The isolation level of a transaction
/// protects data, not the definitions of objects: on SQL Server a procedure that a test replaced and called can run in the other
/// sessions too, before the rollback, also when they are serializable. So such a test must not run next to another one.
/// </summary>
/// <remarks>
/// By the text, not by a parser: a word too many only makes a test run alone. So a comment is removed only when it is one for certain,
/// on every provider. A change that the text does not show, in a procedure that the test calls, is not found.
/// </remarks>
internal static partial class SchemaChangeDetector
{
	public static bool ChangesObjects(TestItem test) =>
		ChangesObjects(test.FileData.Content) || (test.SetupFileData is not null && ChangesObjects(test.SetupFileData.Content));

	internal static bool ChangesObjects(string sql) =>
		SchemaChangeRegex().IsMatch(CommentRegex().Replace(sql, m => m.Groups["certain"].Success ? " " : m.Value));

	// '--' and '/*' can also be in quotes: '...', "...", [...], $tag$...$tag$, E'...\'...'. The quotes then end after them. So text without
	// a character that ends quotes, and without the end of a comment around it, is a comment or all of it is in the quotes: no code is
	// removed with it. Any other comment stays, and a word in it counts.
	// A line comment that stays is matched too, up to the end of the line: a '/*' in it does not begin a comment.
	// '/*' after '*' can be the end of a nested comment: '*/*/'.
	[GeneratedRegex(
		@"(?<certain>--(?:(?!\*/)[^'""\]$\r\n])*(?![^\r\n]))"
		+ @"|--[^\r\n]*"
		+ @"|(?<certain>(?<!\*)/\*(?:(?!/\*|\*/)[^'""\]$])*\*/)")]
	private static partial Regex CommentRegex();

	// sp_refreshsqlmodule compiles an object again and locks it until the end of the transaction, as alter does: the tests next to it wait
	// for the lock or deadlock with it.
	// not a temporary table, which only its session sees: #name on SQL Server (##name is global), create temp table on PostgreSQL.
	[GeneratedRegex(
		@"\b(?:create|alter|drop|truncate)\b(?!\s+table\s+(?:if\s+exists\s+)?(?:tempdb\.\w*\.)?\[?#(?!#))(?!\s+temp(?:orary)?\b)"
		+ @"|\b(?:disable|enable)\s+trigger\b|\bsp_(?:rename|refreshsqlmodule)\b",
		RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex SchemaChangeRegex();
}
