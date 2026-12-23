using System.Text.RegularExpressions;

namespace DbLive.Deployers.Testing;

/// <summary>
/// Finds the SQL tests that change database objects, in the test or in its <c>setup.test.sql</c>. The isolation level of a transaction
/// protects data, not the definitions of objects: on SQL Server a procedure that a test replaced and called can run in the other
/// sessions too, before the rollback, also when they are serializable. So such a test must not run next to another one.
/// </summary>
/// <remarks>
/// By the text, not by a parser: a word too many only makes a test run alone. A change that the text does not show, in a procedure
/// that the test calls, is not found.
/// </remarks>
internal static partial class SchemaChangeDetector
{
	public static bool ChangesObjects(TestItem test) =>
		ChangesObjects(test.FileData.Content) || (test.SetupFileData is not null && ChangesObjects(test.SetupFileData.Content));

	internal static bool ChangesObjects(string sql) =>
		SchemaChangeRegex().IsMatch(StringOrCommentRegex().Replace(sql, m => m.Groups["string"].Success ? m.Value : " "));

	// a string stays: exec('create or alter procedure ...'). It is matched so that '--' in it does not begin a comment.
	[GeneratedRegex(@"(?<string>'[^']*')|--[^\n]*|/\*.*?\*/", RegexOptions.Singleline)]
	private static partial Regex StringOrCommentRegex();

	// not a temporary table, which only its session sees: #name on SQL Server (##name is global), create temp table on PostgreSQL.
	[GeneratedRegex(
		@"\b(?:create|alter|drop|truncate)\b(?!\s+table\s+(?:if\s+exists\s+)?(?:tempdb\.\w*\.)?\[?#(?!#))(?!\s+temp(?:orary)?\b)"
		+ @"|\b(?:disable|enable)\s+trigger\b|\bsp_rename\b",
		RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex SchemaChangeRegex();
}
