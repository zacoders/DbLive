
namespace DbLive.Tests.Testing;

public class UnitTestResultCheckerRowsUnorderedTests
{
	private static readonly List<SqlColumn> IdAndName = [new SqlColumn("Id", "int"), new SqlColumn("Name", "nvarchar(30)")];

	[Theory]
	[InlineData("rows-unordered")]
	[InlineData("rows-with-schema-unordered")]
	[InlineData("Rows-Unordered")]
	public void Same_rows_in_another_order_pass(string assertValue)
	{
		SqlResult actual = new(IdAndName, [new SqlRow(3, "c"), new SqlRow(1, "a"), new SqlRow(2, DBNull.Value)]);
		SqlResult expected = new(IdAndName, [new SqlRow(1, "a"), new SqlRow(2, DBNull.Value), new SqlRow(3, "c")]);

		ValidationResult validationResult = Check([actual], assertValue, [expected]);

		Assert.True(validationResult.IsValid, validationResult.Output);
	}

	[Fact]
	public void No_rows_on_both_sides_pass()
	{
		ValidationResult validationResult = Check([new SqlResult(IdAndName, [])], "rows-unordered", [new SqlResult(IdAndName, [])]);

		Assert.True(validationResult.IsValid, validationResult.Output);
	}

	[Fact]
	public void Equal_rows_in_another_order_pass()
	{
		ValidationResult validationResult = Check([Ids(2, 1, 1)], "rows-unordered", [Ids(1, 2, 1)]);

		Assert.True(validationResult.IsValid, validationResult.Output);
	}

	/// <summary>
	/// The rows are a multiset: a comparison as sets finds 1 and 2 on both sides and passes.
	/// </summary>
	[Fact]
	public void Equal_rows_another_number_of_times_fail()
	{
		ValidationResult validationResult = Check([Ids(1, 2, 2)], "rows-unordered", [Ids(1, 1, 2)]);

		Assert.False(validationResult.IsValid);
		Assert.Equal(
			"""
			Data for one or more rows does not match, in any order:
			Columns: Id: int
			Expected rows not found: 1
			[Row 2]> 1
			Actual rows not expected: 1
			[Row 3]> 2
			"""
			, validationResult.Output
		);
	}

	[Fact]
	public void Missing_and_extra_rows_are_listed()
	{
		SqlResult actual = new(IdAndName, [new SqlRow(4, "d"), new SqlRow(2, "b"), new SqlRow(1, DBNull.Value)]);
		SqlResult expected = new(IdAndName, [new SqlRow(1, "a"), new SqlRow(2, "b"), new SqlRow(3, "c")]);

		ValidationResult validationResult = Check([actual], "rows-unordered", [expected]);

		Assert.False(validationResult.IsValid);
		Assert.Equal(
			"""
			Data for one or more rows does not match, in any order:
			Columns: Id: int,Name: nvarchar(30)
			Expected rows not found: 2
			[Row 1]> 1, "a"
			[Row 3]> 3, "c"
			Actual rows not expected: 2
			[Row 1]> 4, "d"
			[Row 3]> 1, null
			"""
			, validationResult.Output
		);
	}

	[Fact]
	public void Only_the_first_ten_rows_are_listed()
	{
		ValidationResult validationResult = Check([Ids([.. Enumerable.Range(101, 12)])], "rows-unordered", [Ids([.. Enumerable.Range(1, 12)])]);

		Assert.False(validationResult.IsValid);
		string[] lines = validationResult.Output!.Split(Environment.NewLine);
		Assert.Equal("Expected rows not found: 12", lines[2]);
		Assert.Equal("[Row 10]> 10", lines[12]);
		Assert.Equal("... and 2 more", lines[13]);
		Assert.Equal("Actual rows not expected: 12", lines[14]);
		Assert.Equal("[Row 10]> 110", lines[24]);
		Assert.Equal("... and 2 more", lines[25]);
		Assert.Equal(26, lines.Length);
	}

	/// <summary>
	/// A row is matched as a whole: the values of two columns do not run together, also when a value contains the separator.
	/// </summary>
	[Fact]
	public void Values_of_the_columns_do_not_run_together()
	{
		List<SqlColumn> columns = [new SqlColumn("A", "text"), new SqlColumn("B", "text")];

		ValidationResult validationResult = Check(
			[new SqlResult(columns, [new SqlRow("x\", \"y", "z")])],
			"rows-unordered",
			[new SqlResult(columns, [new SqlRow("x", "y\", \"z")])]
		);

		Assert.False(validationResult.IsValid);
	}

	[Fact]
	public void Another_number_of_rows_fails()
	{
		ValidationResult validationResult = Check([Ids(1, 2, 3)], "rows-unordered", [Ids(1, 2)]);

		Assert.False(validationResult.IsValid);
		Assert.Equal(
			"""
			Expected 2 row(s), but 3 received.
			Columns: Id: int
			Actual rows not expected: 1
			[Row 3]> 3
			"""
			, validationResult.Output
		);
	}

	[Fact]
	public void Column_types_are_compared_only_with_schema()
	{
		SqlResult actual = new([new SqlColumn("Id", "bigint")], [new SqlRow(2L), new SqlRow(1L)]);

		ValidationResult withoutSchema = Check([actual], "rows-unordered", [Ids(1, 2)]);
		ValidationResult withSchema = Check([actual], "rows-with-schema-unordered", [Ids(1, 2)]);

		Assert.True(withoutSchema.IsValid, withoutSchema.Output);
		Assert.False(withSchema.IsValid);
		Assert.Equal(
			"""
			Columns does not match:
			Expected columns: Id: int
			Actual columns:   Id: bigint
			Actual rows:
			[Row 1]> 2
			[Row 2]> 1
			"""
			, withSchema.Output
		);
	}

	/// <summary>
	/// Any order is for the rows of a result set, not for the result sets.
	/// </summary>
	[Fact]
	public void Result_sets_are_compared_by_position()
	{
		ValidationResult sameOrder = Check([Ids(2, 1), Ids(4, 3)], "rows-unordered", [Ids(1, 2), Ids(3, 4)]);
		ValidationResult anotherOrder = Check([Ids(4, 3), Ids(2, 1)], "rows-unordered", [Ids(1, 2), Ids(3, 4)]);

		Assert.True(sameOrder.IsValid, sameOrder.Output);
		Assert.False(anotherOrder.IsValid);
		Assert.StartsWith("Result set 1:", anotherOrder.Output);
	}

	[Fact]
	public void Value_that_cannot_be_compared_fails_the_test()
	{
		SqlResult actual = new([new SqlColumn("Id", "int")], [new SqlRow(1), new SqlRow(new NoProperties())]);

		ValidationResult validationResult = Check([actual], "rows-unordered", [Ids(1, 2)]);

		Assert.False(validationResult.IsValid);
		Assert.StartsWith($"Cannot compare the actual value of the column 'Id' in row 2, of the type {typeof(NoProperties)}: ", validationResult.Output);
	}

	[Theory]
	[InlineData("rows", "rows-unordered")]
	[InlineData("rows-with-schema", "rows-with-schema-unordered")]
	public void Rows_in_another_order_fail_an_ordered_assert_with_a_hint(string assertValue, string unorderedAssertValue)
	{
		ValidationResult validationResult = Check([Ids(1, 3, 2)], assertValue, [Ids(1, 2, 3)]);

		Assert.False(validationResult.IsValid);
		Assert.Equal(
			$"""
			Data for one or more rows does not match: 2 of 3 rows.
			[Row 2] Id: expected 2, actual 3
			The rows are the same, in another order. If the tested code does not promise an order, use the assert '{unorderedAssertValue}'.
			"""
			, validationResult.Output
		);
	}

	[Fact]
	public void Other_rows_fail_an_ordered_assert_without_the_hint()
	{
		ValidationResult validationResult = Check([Ids(2, 1, 1)], "rows", [Ids(1, 2, 2)]);

		Assert.False(validationResult.IsValid);
		Assert.Equal(
			"""
			Data for one or more rows does not match: 3 of 3 rows by position, 1 in any order.
			Columns: Id: int
			Expected rows not found: 1
			[Row 3]> 2
			Actual rows not expected: 1
			[Row 3]> 1
			"""
			, validationResult.Output
		);
	}

	private static SqlResult Ids(params int[] ids) => new([new SqlColumn("Id", "int")], [.. ids.Select(id => new SqlRow(id))]);

	private static ValidationResult Check(List<SqlResult> actual, string assertValue, List<SqlResult> expected)
	{
		SqlResult assertMark = new([new SqlColumn("assert", "...")], [new SqlRow(assertValue)]);

		return new UnitTestResultChecker().ValidateTestResult([.. actual, assertMark, .. expected]);
	}

	private sealed class NoProperties;
}
