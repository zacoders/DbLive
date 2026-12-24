namespace DbLive.Tests.Testing;

/// <summary>
/// What the message of a failed test shows (0099-09): one run must give every fact needed to fix the test.
/// </summary>
public class UnitTestResultCheckerFailureMessageTests
{
	private static readonly List<SqlColumn> Orders =
	[
		new SqlColumn("Id", "int"), new SqlColumn("Status", "nvarchar(20)"), new SqlColumn("Note", "nvarchar(max)")
	];

	[Fact]
	public void Rows_that_differ_are_shown_by_column()
	{
		SqlResult expected = new(Orders, [new SqlRow(1, "New", "a"), new SqlRow(2, "Paid", "b"), new SqlRow(3, "New", DBNull.Value)]);
		SqlResult actual = new(Orders, [new SqlRow(1, "New", "a"), new SqlRow(2, "Cancelled", "b"), new SqlRow(4, "New", "x")]);

		AssertFails(
			"""
			Data for one or more rows does not match: 2 of 3 rows.
			[Row 2] Status: expected "Paid", actual "Cancelled"
			[Row 3] Id: expected 3, actual 4; Note: expected null, actual "x"
			""",
			Check([actual], "rows", [expected])
		);
	}

	[Fact]
	public void Only_the_first_ten_rows_that_differ_are_shown()
	{
		ValidationResult validationResult = Check([Ids([.. Enumerable.Range(101, 12)])], "rows", [Ids([.. Enumerable.Range(1, 12)])]);

		string[] lines = validationResult.Output.Split(Environment.NewLine);
		Assert.Equal("Data for one or more rows does not match: 12 of 12 rows.", lines[0]);
		Assert.Equal("[Row 10] Id: expected 10, actual 110", lines[10]);
		Assert.Equal("... and 2 more", lines[11]);
		Assert.Equal(12, lines.Length);
	}

	/// <summary>
	/// By position all four rows differ, and nobody sees that only one row is missing and only one is extra.
	/// </summary>
	[Theory]
	[InlineData("rows")]
	[InlineData("rows-with-schema")]
	public void Shifted_rows_are_shown_as_the_rows_without_a_pair(string assertValue)
	{
		AssertFails(
			"""
			Data for one or more rows does not match: 4 of 4 rows by position, 1 in any order.
			Columns: Code: varchar(10)
			Expected rows not found: 1
			[Row 1]> "A"
			Actual rows not expected: 1
			[Row 4]> "E"
			""",
			Check([Codes("B", "C", "D", "E")], assertValue, [Codes("A", "B", "C", "D")])
		);
	}

	[Theory]
	[InlineData("rows")]
	[InlineData("rows-with-schema")]
	[InlineData("rows-unordered")]
	[InlineData("rows-with-schema-unordered")]
	public void Another_number_of_rows_shows_the_rows_without_a_pair(string assertValue)
	{
		SqlResult expected = new(Orders, [new SqlRow(1, "New", "a"), new SqlRow(2, "Paid", "b")]);
		SqlResult actual = new(Orders, [new SqlRow(1, "New", "a"), new SqlRow(2, "Cancelled", "b"), new SqlRow(3, "New", DBNull.Value)]);

		AssertFails(
			"""
			Expected 2 row(s), but 3 received.
			Columns: Id: int,Status: nvarchar(20),Note: nvarchar(max)
			Expected rows not found: 1
			[Row 2]> 2, "Paid", "b"
			Actual rows not expected: 2
			[Row 2]> 2, "Cancelled", "b"
			[Row 3]> 3, "New", null
			""",
			Check([actual], assertValue, [expected])
		);
	}

	/// <summary>Without the last line only the run after the fix of the number of rows would show that the order is wrong too.</summary>
	[Theory]
	[InlineData("rows", "rows-unordered")]
	[InlineData("rows-with-schema", "rows-with-schema-unordered")]
	public void Another_number_of_rows_says_that_the_other_rows_are_in_another_order(string assertValue, string unorderedAssertValue)
	{
		AssertFails(
			$"""
			Expected 3 row(s), but 4 received.
			Columns: Id: int
			Expected rows not found: 1
			[Row 3]> 3
			Actual rows not expected: 2
			[Row 2]> 4
			[Row 4]> 5
			The other rows are the same, in another order. If the tested code does not promise an order, use the assert '{unorderedAssertValue}'.
			""",
			Check([Ids(2, 4, 1, 5)], assertValue, [Ids(1, 2, 3)])
		);
	}

	[Theory]
	[InlineData("rows-unordered")]
	[InlineData("rows-with-schema-unordered")]
	public void Unordered_assert_says_nothing_about_the_order(string assertValue)
	{
		Assert.DoesNotContain("another order", Check([Ids(2, 1, 3)], assertValue, [Ids(1, 2)]).Output);
	}

	/// <summary>The first line is that of shifted rows (<see cref="Shifted_rows_are_shown_as_the_rows_without_a_pair"/>), whose order is right.</summary>
	[Fact]
	public void Same_number_of_rows_says_that_the_other_rows_are_in_another_order()
	{
		AssertFails(
			"""
			Data for one or more rows does not match: 4 of 4 rows by position, 1 in any order.
			Columns: Code: varchar(10)
			Expected rows not found: 1
			[Row 1]> "A"
			Actual rows not expected: 1
			[Row 4]> "E"
			The other rows are the same, in another order. If the tested code does not promise an order, use the assert 'rows-unordered'.
			""",
			Check([Codes("C", "D", "B", "E")], "rows", [Codes("A", "B", "C", "D")])
		);
	}

	/// <summary>
	/// Any of the equal rows can be the missing one: without the first A the order is right, so the message must not call it wrong. The
	/// rows that are not in question are still compared.
	/// </summary>
	[Theory]
	[InlineData("A,B,A", "B,A", false)]
	[InlineData("B,A", "A,B,A", false)]
	[InlineData("A,B,A,C", "C,B,A", true)]
	[InlineData("A,A,B,C", "A,A,C,B,D", true)]
	[InlineData("A,B,A,C", "A,B,A,C,D", false)]
	public void Another_order_is_named_only_when_it_is_certain(string expected, string actual, bool isAnotherOrder)
	{
		ValidationResult validationResult = Check([Codes(actual.Split(','))], "rows", [Codes(expected.Split(','))]);

		Assert.False(validationResult.IsValid);
		Assert.Equal(isAnotherOrder, validationResult.Output.Contains("The other rows are the same, in another order."));
	}

	[Fact]
	public void The_extra_row_of_many_is_shown()
	{
		AssertFails(
			"""
			Expected 49 row(s), but 50 received.
			Columns: Id: int
			Actual rows not expected: 1
			[Row 50]> 50
			""",
			Check([Ids([.. Enumerable.Range(1, 50)])], "rows", [Ids([.. Enumerable.Range(1, 49)])])
		);
	}

	[Fact]
	public void No_actual_rows_shows_the_expected_ones()
	{
		AssertFails(
			"""
			Expected 1 row(s), but 0 received.
			Columns: Id: int
			Expected rows not found: 1
			[Row 1]> 1
			""",
			Check([Ids()], "rows", [Ids(1)])
		);
	}

	[Theory]
	[InlineData("empty", 0)]
	[InlineData("single-row", 1)]
	[InlineData("row-count=3", 3)]
	public void Row_count_shows_the_first_ten_actual_rows(string assertValue, int expectedCount)
	{
		ValidationResult validationResult = Check([Ids([.. Enumerable.Range(1, 12)])], assertValue, []);

		string[] lines = validationResult.Output.Split(Environment.NewLine);
		Assert.Equal($"Expected {expectedCount} row(s), but 12 received.", lines[0]);
		Assert.Equal("Columns: Id: int", lines[1]);
		Assert.Equal("Actual rows:", lines[2]);
		Assert.Equal("[Row 10]> 10", lines[12]);
		Assert.Equal("... and 2 more", lines[13]);
		Assert.Equal(14, lines.Length);
	}

	[Fact]
	public void Row_count_without_actual_rows_has_nothing_to_show()
	{
		AssertFails("Expected 3 row(s), but 0 received.", Check([Ids()], "row-count=3", []));
	}

	[Theory]
	[InlineData("empty")]
	[InlineData("single-row")]
	[InlineData("row-count=3")]
	public void Row_count_lists_the_result_sets_when_several_came(string assertValue)
	{
		AssertFails(
			"""
			Only one result set is expected, but multiple received.
			Actual result sets:
			[Result set 1] 0 row(s), columns: Id: int
			[Result set 2] 2 row(s), columns: Id: int,Status: nvarchar(20),Note: nvarchar(max)
			""",
			Check([Ids(), new SqlResult(Orders, [new SqlRow(1, "a", "b"), new SqlRow(2, "a", "b")])], assertValue, [])
		);
	}

	[Fact]
	public void Only_the_first_ten_result_sets_are_listed()
	{
		ValidationResult validationResult = Check([.. Enumerable.Range(1, 12).Select(id => Ids(id))], "rows", [Ids(1)]);

		string[] lines = validationResult.Output.Split(Environment.NewLine);
		Assert.Equal("Expected 1 result set(s), but 12 received.", lines[0]);
		Assert.Equal("Actual result sets:", lines[1]);
		Assert.Equal("[Result set 10] 1 row(s), columns: Id: int", lines[11]);
		Assert.Equal("... and 2 more", lines[12]);
		Assert.Equal(13, lines.Length);
	}

	[Fact]
	public void No_actual_result_set_has_nothing_to_list()
	{
		AssertFails("Expected 1 result set(s), but 0 received.", Check([], "rows", [Ids(1)]));
	}

	[Theory]
	[InlineData("rows")]
	[InlineData("rows-unordered")]
	public void Other_columns_show_the_actual_rows(string assertValue)
	{
		SqlResult actual = new([new SqlColumn("Id", "int"), new SqlColumn("State", "nvarchar(20)")], [new SqlRow(1, "New")]);
		SqlResult expected = new([new SqlColumn("Id", "int"), new SqlColumn("Status", "nvarchar(20)")], [new SqlRow(1, "Paid")]);

		AssertFails(
			"""
			Columns does not match:
			Expected columns: Id: int, Status: nvarchar(20)
			Actual columns:   Id: int, State: nvarchar(20)
			Actual rows:
			[Row 1]> 1, "New"
			""",
			Check([actual], assertValue, [expected])
		);
	}

	[Fact]
	public void Other_columns_without_actual_rows_say_so()
	{
		AssertFails(
			"""
			Columns does not match:
			Expected columns: Code: varchar(10)
			Actual columns:   Id: int
			Actual rows: none
			""",
			Check([Ids()], "rows", [Codes("A")])
		);
	}

	[Fact]
	public void All_result_sets_that_fail_are_shown()
	{
		AssertFails(
			"""
			Result set 1:
			Data for one or more rows does not match: 1 of 1 rows.
			[Row 1] Id: expected 1, actual 2
			Result set 3:
			Expected 0 row(s), but 1 received.
			Columns: Code: varchar(10)
			Actual rows not expected: 1
			[Row 1]> "A"
			Result set 4:
			Columns does not match:
			Expected columns: Id: int
			Actual columns:   Code: varchar(10)
			Actual rows: none
			""",
			Check([Ids(2), Ids(5), Codes("A"), Codes()], "rows", [Ids(1), Ids(5), Codes(), Ids()])
		);
	}

	/// <summary>
	/// The types are named when they explain the difference. The names alone differ in almost every test ('Paid' is varchar(4), the column
	/// nvarchar(20)), and two .NET types can be one SQL type: PostgreSQL arrays with and without a NULL element.
	/// </summary>
	[Fact]
	public void Types_are_shown_only_when_they_differ_as_values()
	{
		SqlResult expected = new(
			[
				new SqlColumn("Amount", "int"), new SqlColumn("Status", "varchar(4)"), new SqlColumn("Closed", "int"),
				new SqlColumn("Ids", "integer[]")
			],
			[new SqlRow(150, "Paid", DBNull.Value, new int[] { 1, 2 })]
		);
		SqlResult actual = new(
			[
				new SqlColumn("Amount", "decimal(10, 2)"), new SqlColumn("Status", "nvarchar(20)"), new SqlColumn("Closed", "bit"),
				new SqlColumn("Ids", "integer[]")
			],
			[new SqlRow(150.00m, "New", true, new int?[] { 1, null })]
		);

		AssertFails(
			"""
			Data for one or more rows does not match: 1 of 1 rows.
			[Row 1] Amount: expected 150 (int), actual 150.00 (decimal(10, 2)); Status: expected "Paid", actual "New"; Closed: expected null, actual true; Ids: expected [1,2], actual [1,null]
			""",
			Check([actual], "rows", [expected])
		);
	}

	[Fact]
	public void Columns_without_a_name_of_their_own_are_numbered()
	{
		List<SqlColumn> columns =
		[
			new SqlColumn("Id", "int"), new SqlColumn("", "int"), new SqlColumn("?column?", "int"), new SqlColumn("Id", "int"),
			new SqlColumn("id", "int")
		];

		AssertFails(
			"""
			Data for one or more rows does not match: 1 of 1 rows.
			[Row 1] Id (column 1): expected 1, actual 0; column 2: expected 2, actual 0; column 3: expected 3, actual 0; Id (column 4): expected 4, actual 0; id: expected 5, actual 0
			""",
			Check([new SqlResult(columns, [new SqlRow(0, 0, 0, 0, 0)])], "rows", [new SqlResult(columns, [new SqlRow(1, 2, 3, 4, 5)])])
		);
	}

	/// <summary>
	/// The position is that of the character in the value, as substring() counts it, not in the printed text with its quotes and escapes.
	/// </summary>
	[Fact]
	public void Long_values_show_the_place_of_the_difference()
	{
		string before = "\"quoted\"\r\n" + new string('a', 1507) + "amount is 150 ";
		string after = ", to be paid" + new string('z', 1000);
		SqlResult expected = new(Orders, [new SqlRow(1, "Paid", before + "EUR" + after)]);
		SqlResult actual = new(Orders, [new SqlRow(1, "New", before + "USD" + after + "!")]);

		AssertFails(
			$"""
			Data for one or more rows does not match: 1 of 1 rows.
			[Row 1] Status: expected "Paid", actual "New"
			[Row 1] Note: differs from character 1532
			  expected (2546 characters): ..."{new string('a', 26)}amount is 150 EUR, to be paid{new string('z', 25)}"...
			  actual (2547 characters):   ..."{new string('a', 26)}amount is 150 USD, to be paid{new string('z', 25)}"...
			""",
			Check([actual], "rows", [expected])
		);
	}

	[Fact]
	public void Long_value_against_its_beginning_shows_where_the_shorter_one_ends()
	{
		string text = new('a', 300);

		AssertFails(
			$"""
			Data for one or more rows does not match: 1 of 1 rows.
			[Row 1] Note: differs from character 51
			  expected (50 characters): ..."{new string('a', 40)}"
			  actual (300 characters):  ..."{new string('a', 80)}"...
			""",
			Check([new SqlResult(Orders, [new SqlRow(1, "", text)])], "rows", [new SqlResult(Orders, [new SqlRow(1, "", text[..50])])])
		);
	}

	/// <summary>Only the printed text of such a value has characters. Its types are named as those of a short value.</summary>
	[Fact]
	public void Long_values_that_are_not_strings_are_shown_by_their_printed_text()
	{
		SqlResult expected = new([new SqlColumn("V", "integer[]")], [new SqlRow(Enumerable.Repeat(1, 150).ToArray())]);
		SqlResult actual = new([new SqlColumn("V", "bigint[]")], [new SqlRow(Enumerable.Repeat(1L, 149).Append(2L).ToArray())]);

		AssertFails(
			$"""
			Data for one or more rows does not match: 1 of 1 rows.
			[Row 1] V: differs from character 300
			  expected (301 characters, integer[]): ...{string.Concat(Enumerable.Repeat("1,", 20))}1]
			  actual (301 characters, bigint[]):    ...{string.Concat(Enumerable.Repeat("1,", 20))}2]
			""",
			Check([actual], "rows", [expected])
		);
	}

	/// <summary>Two emoji can share their first half: neither the position nor the cut falls inside a character.</summary>
	[Fact]
	public void Long_values_are_not_cut_inside_a_character()
	{
		static string Text(string emoji) => string.Concat(Enumerable.Repeat("😀", 100)) + emoji + string.Concat(Enumerable.Repeat("😀", 100));

		ValidationResult validationResult = Check(
			[new SqlResult(Orders, [new SqlRow(1, "", "x" + Text("😁"))])],
			"rows",
			[new SqlResult(Orders, [new SqlRow(1, "", "x" + Text("😂"))])]
		);

		Assert.Contains("Note: differs from character 202", validationResult.Output);
		Assert.DoesNotContain("\uFFFD", validationResult.Output);
		Assert.DoesNotContain("\\uFFFD", validationResult.Output, StringComparison.OrdinalIgnoreCase);

		ValidationResult cut = Check([new SqlResult(Orders, [new SqlRow(1, "", "x" + Text("😁"))])], "empty", []);

		Assert.DoesNotContain("\\uFFFD", cut.Output, StringComparison.OrdinalIgnoreCase);
		Assert.EndsWith("\"... (403 characters)", cut.Output);
	}

	[Fact]
	public void Long_value_against_NULL_is_cut()
	{
		AssertFails(
			$"""
			Data for one or more rows does not match: 1 of 1 rows.
			[Row 1] Note: expected null, actual "{new string('a', 200)}"... (3000 characters)
			""",
			Check(
				[new SqlResult(Orders, [new SqlRow(1, "", new string('a', 3000))])],
				"rows",
				[new SqlResult(Orders, [new SqlRow(1, "", DBNull.Value)])]
			)
		);
	}

	[Fact]
	public void Long_values_are_cut_in_the_actual_rows()
	{
		SqlResult actual = new(
			Orders,
			[new SqlRow(1, new string('b', 200), new string('a', 3000)), new SqlRow(2, "", new byte[300])]
		);

		AssertFails(
			$"""
			Expected 0 row(s), but 2 received.
			Columns: Id: int,Status: nvarchar(20),Note: nvarchar(max)
			Actual rows:
			[Row 1]> 1, "{new string('b', 200)}", "{new string('a', 200)}"... (3000 characters)
			[Row 2]> 2, "", "{new string('A', 199)}... (402 characters)
			""",
			Check([actual], "empty", [])
		);
	}

	/// <summary>A cut could hide the only difference between two rows.</summary>
	[Fact]
	public void Long_values_are_whole_in_the_rows_without_a_pair()
	{
		string text = new('a', 3000);

		AssertFails(
			$"""
			Expected 1 row(s), but 2 received.
			Columns: Code: varchar(10)
			Actual rows not expected: 1
			[Row 2]> "{text}b"
			""",
			Check([Codes(text, text + "b")], "rows", [Codes(text)])
		);
	}

	[Fact]
	public void Value_that_cannot_be_written_does_not_hide_the_number_of_rows()
	{
		SqlResult actual = new([new SqlColumn("V", "...")], [new SqlRow(1), new SqlRow(new int[1, 1])]);
		SqlResult expected = new([new SqlColumn("V", "...")], [new SqlRow(1)]);

		ValidationResult validationResult = Check([actual], "rows", [expected]);

		string[] lines = validationResult.Output.Split(Environment.NewLine);
		Assert.Equal("Expected 1 row(s), but 2 received.", lines[0]);
		Assert.StartsWith("Cannot compare the actual value of the column 'V' in row 2, of the type System.Int32[,]: ", lines[1]);
		Assert.Equal("Select the value as text in the test.", lines[^1]);
	}

	[Fact]
	public void Value_that_cannot_be_written_has_its_type_in_the_actual_rows()
	{
		SqlResult actual = new([new SqlColumn("Id", "int"), new SqlColumn("V", "integer[]")], [new SqlRow(1, new int[1, 1])]);

		AssertFails(
			"""
			Expected 0 row(s), but 1 received.
			Columns: Id: int,V: integer[]
			Actual rows:
			[Row 1]> 1, <cannot be printed: System.Int32[,]>
			""",
			Check([actual], "empty", [])
		);
	}

	private static void AssertFails(string message, ValidationResult validationResult)
	{
		Assert.False(validationResult.IsValid);
		Assert.Equal(message.ReplaceLineEndings(), validationResult.Output);
	}

	private static SqlResult Ids(params int[] ids) => new([new SqlColumn("Id", "int")], [.. ids.Select(id => new SqlRow(id))]);

	private static SqlResult Codes(params string[] codes) =>
		new([new SqlColumn("Code", "varchar(10)")], [.. codes.Select(code => new SqlRow(code))]);

	private static ValidationResult Check(List<SqlResult> actual, string assertValue, List<SqlResult> expected)
	{
		SqlResult assertMark = new([new SqlColumn("assert", "...")], [new SqlRow(assertValue)]);

		return new UnitTestResultChecker().ValidateTestResult([.. actual, assertMark, .. expected]);
	}
}
