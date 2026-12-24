
namespace DbLive.Tests.Testing;

public class UnitTestResultCheckerAssertColumnTests
{
	private const string NoAssertMessage =
		"The test has no assert result set. Add one, for example: select 'rows' as assert; "
		+ "a test that checks with throw: select 'no-error' as assert; "
		+ "a test of an error, before the act: select 'error' as expect, 'a part of its text' as message.";

	private static readonly SqlResult ThreeRows = new(
		sqlColumns: [new SqlColumn("Id", "int")],
		resultRows: [new SqlRow(1), new SqlRow(2), new SqlRow(3)]
	);

	[Theory]
	[InlineData("Assert")]
	[InlineData("ASSERT")]
	public void AssertColumn_AnyCase_IsRecognized(string columnName)
	{
		// Arrange
		UnitTestResultChecker checker = new();

		SqlResult assertMark = new(
			sqlColumns: [new SqlColumn(columnName, "...")],
			resultRows: [new SqlRow("row-count=2")]
		);

		// Act
		ValidationResult validationResult = checker.ValidateTestResult([ThreeRows, assertMark]);

		// Assert
		Assert.False(validationResult.IsValid);
		Assert.StartsWith("Expected 2 row(s), but 3 received.", validationResult.Output);
	}

	[Theory]
	[InlineData("ROW-COUNT=3")]
	[InlineData("row-count = 3")]
	[InlineData(" row-count=3 ")]
	public void AssertValue_CaseAndSpaces_AreIgnored(string assertValue)
	{
		// Arrange
		UnitTestResultChecker checker = new();

		SqlResult assertMark = new(
			sqlColumns: [new SqlColumn("assert", "...")],
			resultRows: [new SqlRow(assertValue)]
		);

		// Act
		ValidationResult validationResult = checker.ValidateTestResult([ThreeRows, assertMark]);

		// Assert
		Assert.True(validationResult.IsValid);
	}

	[Theory]
	[InlineData("asstert", "row-count=3", "is named 'asstert'")]
	[InlineData("asert", "rows", "is named 'asert'")]
	[InlineData("Assret", "has-rows", "is named 'Assret'")]
	[InlineData("", "row-count=3", "has no name")]
	[InlineData("?column?", "rows", "has no name")]
	// PostgreSQL names a cast without an alias after its type: select 'rows'::text
	[InlineData("text", "rows", "is named 'text'")]
	[InlineData("result", "no-error", "is named 'result'")]
	public void MisnamedAssertColumn_Throws_With_A_Hint(string columnName, string assertValue, string expectedColumnDescription)
	{
		// Arrange
		UnitTestResultChecker checker = new();

		SqlResult misnamedAssertMark = new(
			sqlColumns: [new SqlColumn(columnName, "...")],
			resultRows: [new SqlRow(assertValue)]
		);

		// Act
		InvalidAssertException ex = Assert.Throws<InvalidAssertException>(() => checker.ValidateTestResult([ThreeRows, misnamedAssertMark]));

		// Assert
		Assert.Equal(
			$"{NoAssertMessage} "
			+ $"A result set with the value '{assertValue}' looks like an assert result set, but its first column {expectedColumnDescription}. "
			+ $"If it is the assert, name the column 'assert': select '{assertValue}' as assert.",
			ex.Message
		);
	}

	[Fact]
	public void AssertColumn_NotTheFirst_Throws_With_A_Hint()
	{
		// Arrange
		UnitTestResultChecker checker = new();

		SqlResult misplacedAssertMark = new(
			sqlColumns: [new SqlColumn("n", "int"), new SqlColumn("Assert", "...")],
			resultRows: [new SqlRow(5, "row-count=3")]
		);

		// Act
		InvalidAssertException ex = Assert.Throws<InvalidAssertException>(() => checker.ValidateTestResult([ThreeRows, misplacedAssertMark]));

		// Assert
		Assert.Equal(
			$"{NoAssertMessage} A result set has a column 'Assert', but it is column 2. It must be the first column of its result set.",
			ex.Message
		);
	}

	[Theory]
	[InlineData("expct", "error", "is named 'expct'")]
	[InlineData("", "Error", "has no name")]
	[InlineData("?column?", "error", "has no name")]
	public void MisnamedExpectColumn_Throws_With_A_Hint(string columnName, string value, string expectedColumnDescription)
	{
		// Arrange
		UnitTestResultChecker checker = new();

		SqlResult misnamedExpect = new(
			sqlColumns: [new SqlColumn(columnName, "..."), new SqlColumn("message", "...")],
			resultRows: [new SqlRow(value, "boom")]
		);

		// Act
		InvalidAssertException ex = Assert.Throws<InvalidAssertException>(() => checker.ValidateTestResult([misnamedExpect, ThreeRows]));

		// Assert
		Assert.Equal(
			$"{NoAssertMessage} "
			+ $"A result set with the value 'error' looks like an expect result set, but its first column {expectedColumnDescription}. "
			+ "If it is the expected error, name the column 'expect': select 'error' as expect, 'a part of its text' as message.",
			ex.Message
		);
	}

	[Fact]
	public void ExpectColumn_NotTheFirst_Throws_With_A_Hint()
	{
		// Arrange
		UnitTestResultChecker checker = new();

		SqlResult misplacedExpect = new(
			sqlColumns: [new SqlColumn("message", "..."), new SqlColumn("expect", "...")],
			resultRows: [new SqlRow("boom", "error")]
		);

		// Act
		InvalidAssertException ex = Assert.Throws<InvalidAssertException>(() => checker.ValidateTestResult([misplacedExpect]));

		// Assert
		Assert.Equal(
			$"{NoAssertMessage} A result set has a column 'expect', but it is column 2. It must be the first column of its result set.",
			ex.Message
		);
	}

	[Fact]
	public void AssertValue_Error_Throws_And_Names_Expect()
	{
		// Arrange
		UnitTestResultChecker checker = new();

		SqlResult assertMark = new(
			sqlColumns: [new SqlColumn("assert", "...")],
			resultRows: [new SqlRow("error")]
		);

		// Act
		InvalidAssertException ex = Assert.Throws<InvalidAssertException>(() => checker.ValidateTestResult([assertMark]));

		// Assert
		Assert.Equal(
			"'error' is not an assert. A test states the error it expects before the act: "
			+ "select 'error' as expect, 'a part of its text' as message.",
			ex.Message
		);
	}

	[Fact]
	public void NoResultSets_Throws()
	{
		// Arrange
		UnitTestResultChecker checker = new();

		// Act
		InvalidAssertException ex = Assert.Throws<InvalidAssertException>(() => checker.ValidateTestResult([]));

		// Assert
		Assert.Equal(NoAssertMessage, ex.Message);
	}

	[Theory]
	[InlineData("asstert", "some value")]
	[InlineData("Status", "Pending")]
	[InlineData("Name", null)]
	public void NoAssertColumn_NotLikeAssert_Throws(string columnName, string? value)
	{
		// Arrange
		UnitTestResultChecker checker = new();

		SqlResult result = new(
			sqlColumns: [new SqlColumn(columnName, "nvarchar(20)")],
			resultRows: [new SqlRow([value!])]
		);

		// Act
		InvalidAssertException ex = Assert.Throws<InvalidAssertException>(() => checker.ValidateTestResult([ThreeRows, result]));

		// Assert
		Assert.Equal(NoAssertMessage, ex.Message);
	}

	[Theory]
	[InlineData("no-error")]
	[InlineData("has-rows")]
	[InlineData("row-count=3")]
	[InlineData("empty")]
	[InlineData("Single-Row")]
	public void ResultSetAfterAnAssertThatComparesNoRows_Throws(string assertValue)
	{
		// Arrange
		UnitTestResultChecker checker = new();

		SqlResult assertMark = new(
			sqlColumns: [new SqlColumn("assert", "...")],
			resultRows: [new SqlRow(assertValue)]
		);

		// Act
		InvalidAssertException ex = Assert.Throws<InvalidAssertException>(() => checker.ValidateTestResult([ThreeRows, assertMark, ThreeRows]));

		// Assert: the assert as the test wrote it, single-row not as a row count.
		Assert.Equal(
			$"The assert '{assertValue}' compares no rows, but a result set comes after it. "
			+ "To compare rows use select 'rows' as assert, or remove the result set.",
			ex.Message
		);
	}

	[Theory]
	[InlineData("no-error")]
	[InlineData("has-rows")]
	[InlineData("row-count=3")]
	[InlineData("empty")]
	[InlineData("single-row")]
	public void AssertThatComparesNoRows_BeforeTheAct_Throws(string assertValue)
	{
		// Arrange
		UnitTestResultChecker checker = new();

		SqlResult assertMark = new(
			sqlColumns: [new SqlColumn("assert", "...")],
			resultRows: [new SqlRow(assertValue)]
		);

		// Act
		InvalidAssertException ex = Assert.Throws<InvalidAssertException>(() => checker.ValidateTestResult([assertMark, ThreeRows]));

		// Assert
		Assert.Equal(
			$"No result set comes before the assert '{assertValue}', but one comes after it. Put the assert after the act.",
			ex.Message
		);
	}

	[Fact]
	public void NoError_Valid()
	{
		// Arrange
		UnitTestResultChecker checker = new();

		SqlResult assertMark = new(
			sqlColumns: [new SqlColumn("assert", "...")],
			resultRows: [new SqlRow("no-error")]
		);

		// Act, Assert: the result sets before it are ignored, also when there are none.
		Assert.True(checker.ValidateTestResult([assertMark]).IsValid);
		Assert.True(checker.ValidateTestResult([ThreeRows, ThreeRows, assertMark]).IsValid);
	}

	[Fact]
	public void AssertResultSet_NoRows_Throws()
	{
		// Arrange
		UnitTestResultChecker checker = new();

		SqlResult assertMark = new(
			sqlColumns: [new SqlColumn("assert", "...")],
			resultRows: []
		);

		// Act
		InvalidAssertException ex = Assert.Throws<InvalidAssertException>(() => checker.ValidateTestResult([ThreeRows, assertMark]));

		// Assert
		Assert.Equal("The 'assert' result set has no rows. Example: select 'rows' as assert.", ex.Message);
	}

	[Theory]
	[InlineData("row-count")]
	[InlineData("row-count=abc")]
	// N is digits only: a negative count is never met, and a sign is not a count.
	[InlineData("row-count=-1")]
	[InlineData("row-count=+3")]
	public void AssertValue_RowCountWithoutNumber_Throws(string assertValue)
	{
		// Arrange
		UnitTestResultChecker checker = new();

		SqlResult assertMark = new(
			sqlColumns: [new SqlColumn("assert", "...")],
			resultRows: [new SqlRow(assertValue)]
		);

		// Act
		InvalidAssertException ex = Assert.Throws<InvalidAssertException>(() => checker.ValidateTestResult([ThreeRows, assertMark]));

		// Assert
		Assert.Equal("Please use row-count=[Number] to assert row count. Example: row-count=10.", ex.Message);
	}

	[Fact]
	public void AssertValue_Unknown_Throws_With_The_Supported_Values()
	{
		// Arrange
		UnitTestResultChecker checker = new();

		SqlResult assertMark = new(
			sqlColumns: [new SqlColumn("assert", "...")],
			resultRows: [new SqlRow("row-cnt")]
		);

		// Act
		InvalidAssertException ex = Assert.Throws<InvalidAssertException>(() => checker.ValidateTestResult([ThreeRows, assertMark]));

		// Assert: row-count only with its number.
		Assert.Equal("Unknown assert type row-cnt. Supported values: rows, rows-with-schema, rows-unordered, rows-with-schema-unordered, has-rows, row-count=N, empty, single-row, no-error", ex.Message);
	}
}
