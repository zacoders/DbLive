namespace DbLive.Deployers.Testing;

internal class UnitTestResultChecker : IUnitTestResultChecker
{
	// How many rows without a pair the failure message of rows-unordered prints, of the expected and of the actual ones.
	private const int MaxRowsInMessage = 10;

	public ValidationResult ValidateTestResult(List<SqlResult> multiResult)
	{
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
				return new ValidationResult
				{
					IsValid = false,
					Output = $"""
					Only one result set is expected, but multiple received.
					"""
				};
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

			if (testRunResults.ActualResults[0].Rows.Count == testRunResults.AssertInfo.RowCount)
			{
				return new ValidationResult { IsValid = true };
			}

			return new ValidationResult
			{
				IsValid = false,
				Output = $"""
				Expected {testRunResults.AssertInfo.RowCount} row(s), but {testRunResults.ActualResults[0].Rows.Count} received.
				"""
			};
		}

		// every AssertType that ToAssertInfo gives has its branch above.
		throw new InternalException($"Not supported assert {testRunResults.AssertInfo.AssertType}.");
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
			+ "a test that checks with throw: select 'no-error' as assert.";

		string? hint = MisplacedAssertHint(multiResult) ?? MisnamedAssertHint(multiResult);
		return hint is null ? message : $"{message} {hint}";
	}

	/// <summary>A column `assert` that is not the first one: `select 5 as n, 'row-count=3' as assert`.</summary>
	private static string? MisplacedAssertHint(List<SqlResult> multiResult)
	{
		foreach (SqlResult result in multiResult)
		{
			int index = result.Columns.FindIndex(IsAssertColumn);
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

			string columnName = result.Columns[0].ColumnName;
			bool unnamed = columnName is "" or "?column?"; // SQL Server and PostgreSQL names of an unnamed column
			string columnDescription = unnamed ? "has no name" : $"is named '{columnName}'";
			return $"A result set with the value '{value}' looks like an assert result set, but its first column {columnDescription}. "
				+ $"If it is the assert, name the column 'assert': select '{value}' as assert.";
		}
		return null;
	}

	private ValidationResult CompareResultSets(List<SqlResult> expectedResults, List<SqlResult> actualResults, bool columnTypesCheck, bool anyRowOrder)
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
			return new ValidationResult
			{
				IsValid = false,
				Output = $"""
				Expected {expectedResults.Count} result set(s), but {actualResults.Count} received.
				"""
			};
		}

		for (int i = 0; i < expectedResults.Count; i++)
		{
			ValidationResult compareResult = CompareResults(expectedResults[i], actualResults[i], columnTypesCheck, anyRowOrder);

			if (!compareResult.IsValid)
			{
				if (expectedResults.Count == 1)
				{
					return compareResult;
				}

				return new ValidationResult
				{
					IsValid = false,
					Output = $"""
					Result set {i + 1}:
					{compareResult.Output}
					"""
				};
			}
		}

		return new ValidationResult { IsValid = true };
	}

	private ValidationResult CompareResults(SqlResult expected, SqlResult actual, bool columnTypesCheck, bool anyRowOrder)
	{
		ValidationResult columnsCompareResult = CompareColumns(expected.Columns, actual.Columns, columnTypesCheck);
		if (!columnsCompareResult.IsValid)
			return columnsCompareResult;

		if (expected.Rows.Count != actual.Rows.Count)
		{
			return new ValidationResult
			{
				IsValid = false,
				Output = $"""
				Expected {expected.Rows.Count} row(s), but {actual.Rows.Count} received.
				"""
			};
		}

		if (!TryWriteRows("expected", expected, out List<string>? expectedRows, out ValidationResult? notComparable)
			|| !TryWriteRows("actual", actual, out List<string>? actualRows, out notComparable))
		{
			return notComparable;
		}

		return anyRowOrder
			? CompareRowsInAnyOrder(expected.Columns, expectedRows, actualRows)
			: CompareRowsInOrder(expected.Columns, expectedRows, actualRows, columnTypesCheck);
	}

	private ValidationResult CompareColumns(List<SqlColumn> expected, List<SqlColumn> actual, bool columnTypesCheck)
	{
		bool match = true;

		if (expected.Count != actual.Count)
		{
			match = false;
		}
		else
		{
			for (int i = 0; i < expected.Count; i++)
			{
				if (columnTypesCheck)
				{
					if (expected[i] != actual[i])
					{
						match = false;
					}
				}
				else
				{
					// ordinal, as the record comparison above: a linguistic comparison ignores zero-width characters, and depends on
					// the globalization mode of the machine.
					if (!expected[i].ColumnName.Equals(actual[i].ColumnName, StringComparison.Ordinal))
					{
						match = false;
					}
				}
			}
		}

		if (!match)
		{
			return new ValidationResult
			{
				IsValid = false,
				Output = $"""
				Columns does not match:
				Expected columns: {string.Join(", ", expected)}
				Actual columns:   {string.Join(", ", actual)}
				"""
			};
		}

		return new ValidationResult { IsValid = true };
	}

	private static ValidationResult CompareRowsInOrder(List<SqlColumn> columns, List<string> expectedRows, List<string> actualRows, bool columnTypesCheck)
	{
		for (int i = 0; i < expectedRows.Count; i++)
		{
			if (expectedRows[i] == actualRows[i]) continue;

			string output = $"""
				Data for one or more rows does not match:
				Columns: {string.Join(",", columns)}
				[Row {i + 1}]>
				Expected values: {expectedRows[i]}
				Actual values:   {actualRows[i]}
				""";

			// The number of rows is the same, so then no actual row is left over either.
			if (RowsWithoutPair(expectedRows, actualRows).Count == 0)
			{
				string unorderedAssert = columnTypesCheck ? "rows-with-schema-unordered" : "rows-unordered";
				output = $"""
					{output}
					The rows are the same, in another order. If the tested code does not promise an order, use the assert '{unorderedAssert}'.
					""";
			}

			return new ValidationResult { IsValid = false, Output = output };
		}

		return new ValidationResult { IsValid = true };
	}

	private static ValidationResult CompareRowsInAnyOrder(List<SqlColumn> columns, List<string> expectedRows, List<string> actualRows)
	{
		List<int> notFound = RowsWithoutPair(expectedRows, actualRows);
		if (notFound.Count == 0)
		{
			return new ValidationResult { IsValid = true };
		}

		// The number of rows is the same, so there are as many actual rows without a pair.
		List<int> notExpected = RowsWithoutPair(actualRows, expectedRows);

		return new ValidationResult
		{
			IsValid = false,
			Output = $"""
			Data for one or more rows does not match, in any order:
			Columns: {string.Join(",", columns)}
			Expected rows not found: {notFound.Count}
			{PrintRows(expectedRows, notFound)}
			Actual rows not expected: {notExpected.Count}
			{PrintRows(actualRows, notExpected)}
			"""
		};
	}

	/// <summary>
	/// The indexes of the rows that are not among the other rows. Each of the other rows is the pair of one row only, so of two equal
	/// rows the second one has no pair when the other rows have such a row once.
	/// </summary>
	private static List<int> RowsWithoutPair(List<string> rows, List<string> otherRows)
	{
		Dictionary<string, int> freeRows = otherRows.GroupBy(row => row).ToDictionary(group => group.Key, group => group.Count());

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

	private static string PrintRows(List<string> rows, List<int> indexes)
	{
		IEnumerable<string> lines = indexes.Take(MaxRowsInMessage).Select(i => $"[Row {i + 1}]> {rows[i]}");
		if (indexes.Count > MaxRowsInMessage)
		{
			lines = lines.Append($"... and {indexes.Count - MaxRowsInMessage} more");
		}
		return string.Join(Environment.NewLine, lines);
	}

	/// <summary>
	/// The text of each row, by which the rows are compared and which the failure message prints: the texts of its values
	/// (<see cref="RowValueText"/>), separated by a comma. The texts are JSON, so two rows of the same columns have the same text only
	/// when each value has.
	/// </summary>
	private static bool TryWriteRows(
		string side,
		SqlResult result,
		[NotNullWhen(true)] out List<string>? rows,
		[NotNullWhen(false)] out ValidationResult? notComparable)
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

	private static ValidationResult NotComparable(string side, SqlColumn column, int rowNumber, object value, string? error) => new()
	{
		IsValid = false,
		Output = $"""
		Cannot compare the {side} value of the column '{column.ColumnName}' in row {rowNumber}, of the type {value.GetType()}: {error}
		Select the value as text in the test.
		"""
	};
}
