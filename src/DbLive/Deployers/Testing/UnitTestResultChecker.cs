using System.Text;

namespace DbLive.Deployers.Testing;

internal class UnitTestResultChecker : IUnitTestResultChecker
{
	public ValidationResult ValidateTestResult(List<SqlResult> multiResult)
	{
		ExpectedError? expectedError = ExpectedError.Find(multiResult, out string? mistake);
		if (mistake is not null)
		{
			throw new InvalidAssertException(mistake);
		}

		if (expectedError is not null)
		{
			return Failed([expectedError.IsEmpty
				? $"{EmptyExpectMessage}. The test ran without one. Give the error to expect, for example: {ExpectedError.Example}."
				: "Expected an error, but the test ran without one."
			]);
		}

		TestRunSqlResults testRunResults = GetTestRunResults(multiResult);

		if (testRunResults.AssertInfo.AssertType
			is AssertType.Rows or AssertType.RowsWithSchema or AssertType.RowsUnordered or AssertType.RowsWithSchemaUnordered)
		{
			return CompareResultSets(
				testRunResults.ExpectedResults,
				testRunResults.ActualResults,
				columnTypesCheck: testRunResults.AssertInfo.AssertType is AssertType.RowsWithSchema or AssertType.RowsWithSchemaUnordered,
				anyRowOrder: testRunResults.AssertInfo.AssertType is AssertType.RowsUnordered or AssertType.RowsWithSchemaUnordered
			);
		}

		// the asserts below compare no rows.
		ThrowIfResultSetAfterAssert(testRunResults);

		if (testRunResults.AssertInfo.AssertType == AssertType.NoError)
		{
			// the script ran without an error, or its result sets would not be here.
			return new ValidationResult { IsValid = true };
		}


		if (testRunResults.AssertInfo.AssertType == AssertType.HasRows)
		{
			if (testRunResults.ActualResults.Count > 0
				&& testRunResults.ActualResults[0].Rows.Count > 0)
			{
				return new ValidationResult { IsValid = true };
			}

			return new ValidationResult
			{
				IsValid = false,
				Output = $"""
				Expected any rows, but empty result set received.
				"""
			};
		}


		if (testRunResults.AssertInfo.AssertType == AssertType.RowCount)
		{
			if (testRunResults.ActualResults.Count > 1)
			{
				return Failed([
					"Only one result set is expected, but multiple received.",
					.. ResultSetText.ActualResultSets(testRunResults.ActualResults)
				]);
			}

			if (testRunResults.ActualResults.Count == 0)
			{
				return new ValidationResult
				{
					IsValid = false,
					Output = $"""
					Expected {testRunResults.AssertInfo.RowCount} row(s), but no result set received.
					"""
				};
			}

			SqlResult actual = testRunResults.ActualResults[0];
			if (actual.Rows.Count == testRunResults.AssertInfo.RowCount)
			{
				return new ValidationResult { IsValid = true };
			}

			string message = $"Expected {testRunResults.AssertInfo.RowCount} row(s), but {actual.Rows.Count} received.";
			return actual.Rows.Count == 0
				? Failed([message])
				: Failed([message, ResultSetText.Columns(actual), .. ResultSetText.ActualRows(actual)]);
		}

		// every AssertType that ToAssertInfo gives has its branch above.
		throw new InternalException($"Not supported assert {testRunResults.AssertInfo.AssertType}.");
	}

	public ValidationResult? ValidateTestError(DbLiveSqlException exception, DbProvider provider)
	{
		SqlTestError error = exception.TestError ?? throw new InternalException("The exception has no error of a test.");

		ExpectedError? expectedError = ExpectedError.Find(error.ResultsBeforeError, out string? mistake);
		if (mistake is not null)
		{
			return Failed([mistake, .. TestErrorLines(error)]);
		}

		if (expectedError is null)
		{
			// the act of a test with a misspelled 'expect' raises its error all the same: without the hint only that error would be seen.
			return ExpectHint(error.ResultsBeforeError) is string hint ? Failed([exception.Message, hint]) : null;
		}

		if (expectedError.IsEmpty)
		{
			return Failed([$"{EmptyExpectMessage}.", .. TestErrorLines(error), .. HowToExpectLines(error, provider)]);
		}

		return expectedError.Matches(error)
			? new ValidationResult { IsValid = true }
			: Failed([
				"The test raised another error than the expected one:",
				.. expectedError.Describe(),
				$"Actual message:   {error.Message}",
				$"Actual code:      {error.Code}"
			]);
	}

	private const string EmptyExpectMessage =
		"The 'expect' result set gives neither 'message' nor 'code', so any error would pass the test";

	// without it the short line under the whole text looks like one to complete, and with the whole text the test fails on the next run.
	private const string PartOfTextMessage =
		"The line below has only a part of the text: the whole text can name the test database, which has another name on the next run.";

	private static ValidationResult Failed(IEnumerable<string> lines) =>
		new() { IsValid = false, Output = string.Join(Environment.NewLine, lines) };

	private static string[] TestErrorLines(SqlTestError error) =>
		["The test raised this error:", $"Message: {error.Message}", $"Code:    {error.Code}"];

	/// <summary>
	/// The line to paste into the test. Not for an error of the call itself: with the line the test would pass on a typo in the name of the
	/// procedure.
	/// </summary>
	private static string[] HowToExpectLines(SqlTestError error, DbProvider provider)
	{
		if (error.IsErrorOfCall)
		{
			return [
				"It seems to come from the call itself and not from the code under test: check the name, the parameters and the types of their "
				+ "values. If it is the error to expect, give a part of its text as 'message'."
			];
		}

		// one line of a text of several: the line ends of the file may be others than those of the text.
		string? text = error.TextToExpect.Split('\r', '\n').FirstOrDefault(line => !string.IsNullOrWhiteSpace(line));
		if (text is null)
		{
			return ["To expect it, write:", $"select 'error' as expect, '{error.Code}' as code;"];
		}

		// SQL Server turns the characters that the code page of the database does not have into '?' in a literal without N.
		string prefix = provider == DbProvider.MsSql && !Ascii.IsValid(text) ? "N" : "";
		string[] why = text.Trim() == error.Message.Trim() ? [] : [PartOfTextMessage];
		return [.. why, "To expect it, write:", $"select 'error' as expect, {prefix}'{text.Replace("'", "''")}' as message;"];
	}

	private TestRunSqlResults GetTestRunResults(List<SqlResult> multiResult)
	{
		int? assertResultIndex = UnitTestResultChecker.GetExpectedResultPosition(multiResult);

		if (!assertResultIndex.HasValue)
		{
			throw new InvalidAssertException(NoAssertMessage(multiResult));
		}

		SqlResult expectedResult = multiResult[assertResultIndex.Value];
		if (expectedResult.Rows.Count == 0)
		{
			throw new InvalidAssertException("The 'assert' result set has no rows. Example: select 'rows' as assert.");
		}
		string assertTypeStr = Convert.ToString(expectedResult.Rows[0][0]) ?? "";

		TestRunSqlResults testRunResults = new()
		{
			AssertInfo = assertTypeStr.ToAssertInfo(),
			AssertValue = assertTypeStr,
			ActualResults = multiResult.Take(assertResultIndex.Value).ToList(),
			ExpectedResults = multiResult.Skip(assertResultIndex.Value + 1).ToList()
		};

		return testRunResults;
	}

	private static int? GetExpectedResultPosition(List<SqlResult> multiResult)
	{
		if (multiResult.Count(IsAssertResult) > 1)
		{
			throw new InvalidAssertException("Just one 'assert' result set is allowed.");
		}

		int index = multiResult.FindIndex(IsAssertResult);
		return index < 0 ? null : index;
	}

	private static bool IsAssertResult(SqlResult result) => result.Columns.Count > 0 && IsAssertColumn(result.Columns[0]);

	private static bool IsAssertColumn(SqlColumn column) => column.ColumnName.Equals("assert", StringComparison.OrdinalIgnoreCase);

	/// <summary>
	/// A result set after an assert that compares no rows would be ignored: expected rows that nobody compares, or the act of a test whose
	/// assert stands before it.
	/// </summary>
	private static void ThrowIfResultSetAfterAssert(TestRunSqlResults testRunResults)
	{
		if (testRunResults.ExpectedResults.Count == 0) return;

		throw new InvalidAssertException(testRunResults.ActualResults.Count == 0
			? $"No result set comes before the assert '{testRunResults.AssertValue}', but one comes after it. Put the assert after the act."
			: $"The assert '{testRunResults.AssertValue}' compares no rows, but a result set comes after it. "
				+ "To compare rows use select 'rows' as assert, or remove the result set."
		);
	}

	private static string NoAssertMessage(List<SqlResult> multiResult)
	{
		const string message = "The test has no assert result set. Add one, for example: select 'rows' as assert; "
			+ "a test that checks with throw: select 'no-error' as assert; "
			+ $"a test of an error, before the act: {ExpectedError.Example}.";

		string? hint = MisplacedColumnHint(multiResult, "assert") ?? MisnamedAssertHint(multiResult) ?? ExpectHint(multiResult);
		return hint is null ? message : $"{message} {hint}";
	}

	/// <summary>A column `assert` or `expect` that is not the first one: `select 5 as n, 'row-count=3' as assert`.</summary>
	private static string? MisplacedColumnHint(IReadOnlyList<SqlResult> multiResult, string columnName)
	{
		foreach (SqlResult result in multiResult)
		{
			int index = result.Columns.FindIndex(column => column.ColumnName.Equals(columnName, StringComparison.OrdinalIgnoreCase));
			if (index < 0) continue;

			return $"A result set has a column '{result.Columns[index].ColumnName}', but it is column {index + 1}. "
				+ "It must be the first column of its result set.";
		}
		return null;
	}

	/// <summary>
	/// A first column with an assert value under another name: a typo (`asstert`), another alias, or none (`select 'rows'`). PostgreSQL
	/// names a column without an alias after its type or function (`select 'rows'::text` returns `text`), so any name counts. The act can
	/// return such a value too, a status `empty` for example, so the hint is not certain.
	/// </summary>
	private static string? MisnamedAssertHint(List<SqlResult> multiResult)
	{
		foreach (SqlResult result in multiResult)
		{
			if (result.Columns.Count == 0 || result.Rows.Count == 0) continue;
			if (result.Rows[0][0] is not string value || !value.TryParseAssertInfo(out _)) continue;

			return $"A result set with the value '{value}' looks like an assert result set, but its first column {DescribeName(result.Columns[0])}. "
				+ $"If it is the assert, name the column 'assert': select '{value}' as assert.";
		}
		return null;
	}

	/// <summary>
	/// An <c>expect</c> result set with its column misspelled, without a name, not the first one, or named <c>assert</c>. The act can
	/// return a status <c>error</c> too, so the hint is not certain.
	/// </summary>
	private static string? ExpectHint(IReadOnlyList<SqlResult> multiResult)
	{
		if (MisplacedColumnHint(multiResult, ExpectedError.ColumnName) is string misplaced) return misplaced;

		SqlResult? misnamed = multiResult.FirstOrDefault(result =>
			result.Columns.Count > 0
			&& result.Rows.Count > 0
			&& result.Rows[0][0] is string value
			&& value.Trim().Equals(ExpectedError.Value, StringComparison.OrdinalIgnoreCase)
		);

		return misnamed is null
			? null
			: $"A result set with the value '{ExpectedError.Value}' looks like an expect result set, but its first column "
				+ $"{DescribeName(misnamed.Columns[0])}. If it is the expected error, name the column '{ExpectedError.ColumnName}': "
				+ $"{ExpectedError.Example}.";
	}

	private static string DescribeName(SqlColumn column) => column.HasName ? $"is named '{column.ColumnName}'" : "has no name";

	private static ValidationResult CompareResultSets(List<SqlResult> expectedResults, List<SqlResult> actualResults, bool columnTypesCheck, bool anyRowOrder)
	{
		if (expectedResults.Count == 0)
		{
			return new ValidationResult
			{
				IsValid = false,
				Output = $"""
				No expected result set after the 'assert' result set.
				"""
			};
		}

		if (expectedResults.Count != actualResults.Count)
		{
			return Failed([
				$"Expected {expectedResults.Count} result set(s), but {actualResults.Count} received.",
				.. ResultSetText.ActualResultSets(actualResults)
			]);
		}

		if (expectedResults.Count == 1)
		{
			return CompareResults(expectedResults[0], actualResults[0], columnTypesCheck, anyRowOrder);
		}

		List<string> differences = [];
		for (int i = 0; i < expectedResults.Count; i++)
		{
			ValidationResult compareResult = CompareResults(expectedResults[i], actualResults[i], columnTypesCheck, anyRowOrder);
			if (!compareResult.IsValid)
			{
				differences.AddRange([$"Result set {i + 1}:", compareResult.Output]);
			}
		}

		return differences.Count == 0 ? new ValidationResult { IsValid = true } : Failed(differences);
	}

	private static ValidationResult CompareResults(SqlResult expected, SqlResult actual, bool columnTypesCheck, bool anyRowOrder)
	{
		if (!ColumnsMatch(expected.Columns, actual.Columns, columnTypesCheck))
		{
			return Failed([
				"Columns does not match:",
				$"Expected columns: {string.Join(", ", expected.Columns)}",
				$"Actual columns:   {string.Join(", ", actual.Columns)}",
				.. ResultSetText.ActualRows(actual)
			]);
		}

		string[] otherRowCount = expected.Rows.Count == actual.Rows.Count
			? []
			: [$"Expected {expected.Rows.Count} row(s), but {actual.Rows.Count} received."];

		if (!TryWriteRows("expected", expected, out List<string>? expectedRows, out string[]? notComparable)
			|| !TryWriteRows("actual", actual, out List<string>? actualRows, out notComparable))
		{
			return Failed([.. otherRowCount, .. notComparable]);
		}

		if (otherRowCount.Length > 0)
		{
			return Failed([
				.. otherRowCount,
				.. RowsWithoutPairLines(expected, expectedRows, actualRows),
				.. anyRowOrder ? [] : OrderOfOtherRowsLines(expectedRows, actualRows, columnTypesCheck)
			]);
		}

		return anyRowOrder
			? CompareRowsInAnyOrder(expected, expectedRows, actualRows)
			: CompareRowsInOrder(expected, actual, expectedRows, actualRows, columnTypesCheck);
	}

	// ordinal, as the comparison of the records: a linguistic comparison ignores zero-width characters, and depends on the
	// globalization mode of the machine.
	private static bool ColumnsMatch(List<SqlColumn> expected, List<SqlColumn> actual, bool columnTypesCheck) =>
		columnTypesCheck
			? expected.SequenceEqual(actual)
			: expected.Select(column => column.ColumnName).SequenceEqual(actual.Select(column => column.ColumnName), StringComparer.Ordinal);

	private static ValidationResult CompareRowsInOrder(
		SqlResult expected, SqlResult actual, List<string> expectedRows, List<string> actualRows, bool columnTypesCheck)
	{
		List<int> different = [.. Enumerable.Range(0, expectedRows.Count).Where(i => expectedRows[i] != actualRows[i])];
		if (different.Count == 0)
		{
			return new ValidationResult { IsValid = true };
		}

		string message = $"Data for one or more rows does not match: {different.Count} of {expectedRows.Count} rows";

		// The number of rows is the same, so there are as many actual rows without a pair.
		int withoutPair = RowsWithoutPair(expectedRows, actualRows).Count;
		if (withoutPair == 0)
		{
			return Failed([
				$"{message}.",
				.. ResultSetText.DifferentRow(expected, actual, different[0]),
				AnotherOrderLine("The rows", columnTypesCheck)
			]);
		}

		// One missing row shifts all rows after it: by position they all differ, and the missing one is not seen.
		if (withoutPair < different.Count)
		{
			return Failed([
				$"{message} by position, {withoutPair} in any order.",
				.. RowsWithoutPairLines(expected, expectedRows, actualRows),
				.. OrderOfOtherRowsLines(expectedRows, actualRows, columnTypesCheck)
			]);
		}

		return Failed([$"{message}.", .. ResultSetText.DifferentRows(expected, actual, different)]);
	}

	private static ValidationResult CompareRowsInAnyOrder(SqlResult expected, List<string> expectedRows, List<string> actualRows) =>
		// The number of rows is the same, so without such an expected row there is no such actual row either.
		RowsWithoutPair(expectedRows, actualRows).Count == 0
			? new ValidationResult { IsValid = true }
			: Failed([
				"Data for one or more rows does not match, in any order:",
				.. RowsWithoutPairLines(expected, expectedRows, actualRows)
			]);

	private static IEnumerable<string> RowsWithoutPairLines(SqlResult expected, List<string> expectedRows, List<string> actualRows) =>
		[
			ResultSetText.Columns(expected),
			.. ResultSetText.RowsWithoutPair("Expected rows not found", expectedRows, RowsWithoutPair(expectedRows, actualRows)),
			.. ResultSetText.RowsWithoutPair("Actual rows not expected", actualRows, RowsWithoutPair(actualRows, expectedRows))
		];

	/// <summary>
	/// One line when the rows that have a pair come in another order, or the next run would be the first to say so. Only the rows that both
	/// sides have the same number of times are compared: of the expected rows A, B, A and the actual rows B, A nobody knows which A is
	/// missing, and the order can be right. So the line is never wrong, but another order of such rows alone stays unnoticed.
	/// </summary>
	private static string[] OrderOfOtherRowsLines(List<string> expectedRows, List<string> actualRows, bool columnTypesCheck)
	{
		Dictionary<string, int> expectedCounts = CountRows(expectedRows);
		Dictionary<string, int> actualCounts = CountRows(actualRows);

		return expectedRows.Where(IsOnBothSides).SequenceEqual(actualRows.Where(IsOnBothSides))
			? []
			: [AnotherOrderLine("The other rows", columnTypesCheck)];

		bool IsOnBothSides(string row) => expectedCounts.GetValueOrDefault(row) == actualCounts.GetValueOrDefault(row);
	}

	private static string AnotherOrderLine(string rows, bool columnTypesCheck) =>
		$"{rows} are the same, in another order. If the tested code does not promise an order, "
			+ $"use the assert '{(columnTypesCheck ? "rows-with-schema-unordered" : "rows-unordered")}'.";

	private static Dictionary<string, int> CountRows(List<string> rows) =>
		rows.GroupBy(row => row).ToDictionary(group => group.Key, group => group.Count());

	/// <summary>
	/// The indexes of the rows that are not among the other rows. Each of the other rows is the pair of one row only, so of two equal
	/// rows the second one has no pair when the other rows have such a row once.
	/// </summary>
	private static List<int> RowsWithoutPair(List<string> rows, List<string> otherRows)
	{
		Dictionary<string, int> freeRows = CountRows(otherRows);

		List<int> result = [];
		for (int i = 0; i < rows.Count; i++)
		{
			if (freeRows.TryGetValue(rows[i], out int count) && count > 0)
			{
				freeRows[rows[i]] = count - 1;
			}
			else
			{
				result.Add(i);
			}
		}
		return result;
	}

	/// <summary>
	/// The text of each row, by which the rows are compared and which the lists of rows without a pair print: the texts of its values
	/// (<see cref="RowValueText"/>), separated by a comma. The texts are JSON, so two rows of the same columns have the same text only
	/// when each value has.
	/// </summary>
	private static bool TryWriteRows(
		string side,
		SqlResult result,
		[NotNullWhen(true)] out List<string>? rows,
		[NotNullWhen(false)] out string[]? notComparable)
	{
		rows = null;
		List<string> texts = new(result.Rows.Count);

		foreach (SqlRow row in result.Rows)
		{
			string[] values = new string[row.Count];
			for (int i = 0; i < row.Count; i++)
			{
				if (RowValueText.Write(row[i], out string? error) is not string value)
				{
					notComparable = NotComparable(side, result.Columns[i], rowNumber: texts.Count + 1, row[i], error);
					return false;
				}
				values[i] = value;
			}
			texts.Add(string.Join(", ", values));
		}

		rows = texts;
		notComparable = null;
		return true;
	}

	private static string[] NotComparable(string side, SqlColumn column, int rowNumber, object value, string? error) =>
		[
			$"Cannot compare the {side} value of the column '{column.ColumnName}' in row {rowNumber}, of the type {value.GetType()}: {error}",
			"Select the value as text in the test."
		];
}
