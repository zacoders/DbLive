namespace DbLive.Deployers.Testing;

/// <summary>
/// The lines by which the message of a failed test shows result sets, rows and values. Mostly an LLM reads them, and every fact that is
/// missing costs it one more run of the test.
/// </summary>
internal static class ResultSetText
{
	// How many rows or result sets a list prints. The message is twice in the output of a failed test: written to it, and as the error.
	private const int MaxItems = 10;

	// A value whose printed text is longer is cut, or shown around its first difference.
	private const int MaxValueLength = 200;

	// How many characters of a long value are printed before its first difference, and how many from it on.
	private const int DifferenceContext = 40;

	// Only NULL has this text: that of a string is in quotes.
	private const string Null = "null";

	public static string Columns(SqlResult result) => $"Columns: {ColumnList(result)}";

	/// <summary>One line per result set. Nothing without result sets: the line before says that none came.</summary>
	public static IEnumerable<string> ActualResultSets(List<SqlResult> results) =>
		results.Count == 0
			? []
			: [
				"Actual result sets:",
				.. FirstItems([.. Enumerable.Range(0, results.Count)], i =>
					[$"[Result set {i + 1}] {results[i].Rows.Count} row(s), columns: {ColumnList(results[i])}"])
			];

	/// <summary>The first rows, with long values cut.</summary>
	public static IEnumerable<string> ActualRows(SqlResult result) =>
		result.Rows.Count == 0
			? ["Actual rows: none"]
			: [
				"Actual rows:",
				.. FirstItems([.. Enumerable.Range(0, result.Rows.Count)], i =>
					[$"[Row {i + 1}]> {string.Join(", ", result.Rows[i].Select(CutValue))}"])
			];

	/// <summary>
	/// The rows without a pair on the other side, with whole values: a cut could hide the only difference between two rows.
	/// </summary>
	public static IEnumerable<string> RowsWithoutPair(string title, List<string> rows, List<int> indexes) =>
		indexes.Count == 0
			? []
			: [$"{title}: {indexes.Count}", .. FirstItems(indexes, i => [$"[Row {i + 1}]> {rows[i]}"])];

	/// <summary>The rows at the same position in both result sets, by the columns that differ.</summary>
	public static IEnumerable<string> DifferentRows(SqlResult expected, SqlResult actual, List<int> indexes) =>
		FirstItems(indexes, i => DifferentRow(expected, actual, i));

	/// <summary>
	/// One line with the columns that differ, and three lines for each long value that differs.
	/// </summary>
	public static IEnumerable<string> DifferentRow(SqlResult expected, SqlResult actual, int index)
	{
		List<string> shortDifferences = [];
		List<string> longDifferences = [];

		for (int i = 0; i < expected.Columns.Count; i++)
		{
			object expectedValue = expected.Rows[index][i];
			object actualValue = actual.Rows[index][i];
			string expectedText = PrintValue(expectedValue);
			string actualText = PrintValue(actualValue);
			if (expectedText == actualText) continue;

			string column = ColumnName(expected.Columns, i);
			bool hasNull = expectedText == Null || actualText == Null;

			// The names of the types alone would be noise: the literal 'Paid' is varchar(4), and the column nvarchar(20). They can be the same
			// for two .NET types too: PostgreSQL arrays with and without a NULL element, sql_variant.
			bool showTypes = !hasNull
				&& expectedValue.GetType() != actualValue.GetType()
				&& expected.Columns[i].DataType != actual.Columns[i].DataType;
			string? expectedType = showTypes ? expected.Columns[i].DataType : null;
			string? actualType = showTypes ? actual.Columns[i].DataType : null;

			if (hasNull || (!IsLong(expectedText) && !IsLong(actualText)))
			{
				shortDifferences.Add(
					$"{column}: expected {CutValue(expectedValue)}{InBrackets(expectedType)}, actual {CutValue(actualValue)}{InBrackets(actualType)}"
				);
				continue;
			}

			bool areStrings = expectedValue is string && actualValue is string;
			longDifferences.AddRange(LongDifference(
				$"[Row {index + 1}] {column}",
				areStrings ? (string)expectedValue : expectedText,
				areStrings ? (string)actualValue : actualText,
				areStrings,
				expectedType,
				actualType
			));
		}

		return shortDifferences.Count == 0
			? longDifferences
			: [$"[Row {index + 1}] {string.Join("; ", shortDifferences)}", .. longDifferences];
	}

	private static string[] LongDifference(
		string title, string expected, string actual, bool areStrings, string? expectedType, string? actualType)
	{
		int position = CharacterStart(expected, expected.AsSpan().CommonPrefixLength(actual));

		string expectedTitle = Title("expected", expected, expectedType);
		string actualTitle = Title("actual", actual, actualType);
		int width = Math.Max(expectedTitle.Length, actualTitle.Length);

		return [
			$"{title}: differs from character {position + 1}",
			$"  {expectedTitle.PadRight(width)} {Around(expected)}",
			$"  {actualTitle.PadRight(width)} {Around(actual)}"
		];

		static string Title(string side, string text, string? type) =>
			$"{side} ({text.Length} characters{(type is null ? "" : $", {type}")}):";

		string Around(string text) => Part(text, position - DifferenceContext, position + DifferenceContext, areStrings);
	}

	/// <summary>
	/// The text of the value by which rows compares it, of a long one the beginning and the length.
	/// </summary>
	private static string CutValue(object? value)
	{
		string printed = PrintValue(value);
		if (!IsLong(printed)) return printed;

		string text = value as string ?? printed;
		return text.Length <= MaxValueLength
			? printed
			: $"{Part(text, 0, MaxValueLength, isString: value is string)} ({text.Length} characters)";
	}

	private static string PrintValue(object? value) =>
		RowValueText.Write(value, out _) ?? $"<cannot be printed: {value?.GetType()}>";

	private static bool IsLong(string printedValue) => printedValue.Length > MaxValueLength;

	/// <summary>
	/// A part of a long value, with "..." where the value goes on. A string is cut before it is written as JSON: so its characters are
	/// counted as SQL counts them, and no escape sequence is cut.
	/// </summary>
	private static string Part(string text, int start, int end, bool isString)
	{
		start = CharacterStart(text, Math.Max(start, 0));
		end = CharacterStart(text, Math.Min(end, text.Length));

		string part = text[start..end];
		return $"{(start > 0 ? "..." : "")}{(isString ? PrintValue(part) : part)}{(end < text.Length ? "..." : "")}";
	}

	// Half of a surrogate pair would be printed as another character.
	private static int CharacterStart(string text, int index) =>
		index > 0 && index < text.Length && char.IsSurrogatePair(text[index - 1], text[index]) ? index - 1 : index;

	private static string InBrackets(string? type) => type is null ? "" : $" ({type})";

	private static string ColumnList(SqlResult result) => string.Join(",", result.Columns);

	private static string ColumnName(List<SqlColumn> columns, int index)
	{
		SqlColumn column = columns[index];
		if (!column.HasName) return $"column {index + 1}";

		return columns.Count(other => other.ColumnName == column.ColumnName) > 1
			? $"{column.ColumnName} (column {index + 1})"
			: column.ColumnName;
	}

	private static IEnumerable<string> FirstItems(List<int> indexes, Func<int, IEnumerable<string>> print)
	{
		IEnumerable<string> lines = indexes.Take(MaxItems).SelectMany(print);
		return indexes.Count > MaxItems ? lines.Append($"... and {indexes.Count - MaxItems} more") : lines;
	}
}
