using System.Globalization;

namespace DbLive.Deployers.Testing;

/// <summary>
/// The error that a test expects, from its <c>expect</c> result set, which stands before the act:
/// <c>select 'error' as expect, 'Id must be positive.' as message, 50001 as code</c>.
/// </summary>
internal sealed class ExpectedError
{
	internal const string ColumnName = "expect";
	internal const string Value = "error";
	internal const string Example = "select 'error' as expect, 'a part of its text' as message";

	private const string MessageColumn = "message";
	private const string CodeColumn = "code";

	private readonly List<string> _messages = [];
	private readonly List<string> _codes = [];

	/// <summary>
	/// Neither a message nor a code, or only <c>NULL</c> and empty texts: any error would pass the test, every text contains an empty one.
	/// </summary>
	public bool IsEmpty => _messages.Count == 0 && _codes.Count == 0;

	/// <summary>
	/// The expected error of the test, or null when it has no <c>expect</c> result set, or one written wrong: then
	/// <paramref name="mistake"/> says what to correct.
	/// </summary>
	public static ExpectedError? Find(IReadOnlyCollection<SqlResult> results, out string? mistake)
	{
		mistake = null;

		SqlResult[] expectResults = [.. results.Where(IsExpectResult)];
		if (expectResults.Length == 0) return null;

		mistake = FindMistake(expectResults, results);
		if (mistake is not null) return null;

		ExpectedError expectedError = new();
		SqlResult expect = expectResults[0];
		for (int i = 1; i < expect.Columns.Count; i++)
		{
			string? text = Convert.ToString(expect.Rows[0][i], CultureInfo.InvariantCulture);
			if (string.IsNullOrWhiteSpace(text)) continue;

			if (IsColumn(expect.Columns[i], MessageColumn))
			{
				expectedError._messages.Add(text);
			}
			else
			{
				expectedError._codes.Add(text.Trim());
			}
		}
		return expectedError;
	}

	/// <summary>
	/// The error has every given text and code. The text is a part of the message, case-sensitive, character by character.
	/// </summary>
	public bool Matches(SqlTestError error) =>
		_messages.TrueForAll(message => error.Message.Contains(message, StringComparison.Ordinal))
		&& _codes.TrueForAll(code => code == error.Code);

	/// <summary>The lines of a failure message: what the test gave, and nothing about what it did not give.</summary>
	public IEnumerable<string> Describe() =>
		[
			.. _messages.Select(message => $"Expected message: {message}"),
			.. _codes.Select(code => $"Expected code:    {code}")
		];

	private static bool IsExpectResult(SqlResult result) => result.Columns.Count > 0 && IsColumn(result.Columns[0], ColumnName);

	private static bool IsColumn(SqlColumn column, string name) => column.ColumnName.Equals(name, StringComparison.OrdinalIgnoreCase);

	private static string? FindMistake(SqlResult[] expectResults, IReadOnlyCollection<SqlResult> results)
	{
		// the value first: the act may return a first column of this name itself, also next to an assert and expected rows.
		foreach (SqlResult result in expectResults)
		{
			if (result.Rows.Count == 0)
			{
				return $"The '{ColumnName}' result set has no rows. Example: {Example}. A column of the act with this name needs another alias.";
			}

			string value = Convert.ToString(result.Rows[0][0], CultureInfo.InvariantCulture) ?? "";
			if (!value.Trim().Equals(Value, StringComparison.OrdinalIgnoreCase))
			{
				return $"Unknown expect value '{value}'. The only value is '{Value}': {Example}. "
					+ "A column of the act with this name needs another alias.";
			}
		}

		if (expectResults.Length > 1)
		{
			return $"Just one '{ColumnName}' result set is allowed.";
		}

		if (results.Any(result => result.Columns.Count > 0 && IsColumn(result.Columns[0], "assert")))
		{
			return $"The test has both '{ColumnName}' and 'assert'. A test that expects an error has only '{ColumnName}', before the act: "
				+ "nothing after the error runs. Remove one of them.";
		}

		SqlResult expect = expectResults[0];
		if (expect.Rows.Count > 1)
		{
			return $"The '{ColumnName}' result set has {expect.Rows.Count} rows. It has one row, for the one error that the act raises.";
		}

		// a misspelled column would not be compared, and the test would pass on another error.
		SqlColumn? unknown = expect.Columns.Skip(1).FirstOrDefault(column => !IsColumn(column, MessageColumn) && !IsColumn(column, CodeColumn));
		if (unknown is not null)
		{
			string description = unknown.ColumnName is "" or "?column?" ? "a column without a name" : $"a column '{unknown.ColumnName}'";
			return $"The '{ColumnName}' result set has {description}. Its columns are '{ColumnName}', '{MessageColumn}' and '{CodeColumn}'.";
		}

		return null;
	}
}
