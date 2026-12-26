namespace DbLive.Tests.Testing;

/// <summary>
/// The error that a test expects: the <c>expect</c> result set before the act.
/// </summary>
public class UnitTestResultCheckerExpectTests
{
	private const string Example = "select 'error' as expect, 'a part of its text' as message";

	private static readonly SqlResult ActResult = new(
		sqlColumns: [new SqlColumn("Id", "int")],
		resultRows: [new SqlRow(1), new SqlRow(2)]
	);

	private static SqlResult Expect(params (string Column, object? Value)[] columns) => new(
		sqlColumns: [new SqlColumn("expect", "..."), .. columns.Select(c => new SqlColumn(c.Column, "..."))],
		resultRows: [new SqlRow(["error", .. columns.Select(c => c.Value ?? DBNull.Value)])]
	);

	private static ValidationResult? ValidateError(
		SqlResult[] results,
		string message = "Id must be positive.",
		string code = "50001",
		string? textToExpect = null,
		bool isErrorOfCall = false,
		DbProvider provider = DbProvider.MsSql
	) => new UnitTestResultChecker().ValidateTestError(
		new DbLiveSqlException("message of the exception")
		{
			TestError = new SqlTestError
			{
				Message = message,
				Code = code,
				TextToExpect = textToExpect ?? message,
				IsErrorOfCall = isErrorOfCall,
				ResultsBeforeError = results
			}
		},
		provider
	);

	private static void AssertFailed(string expectedOutput, ValidationResult? result)
	{
		Assert.NotNull(result);
		Assert.False(result.IsValid);
		Assert.Equal(expectedOutput.ReplaceLineEndings(), result.Output.ReplaceLineEndings());
	}

	public static TheoryData<string, object?, string, object?> MatchingExpects => new()
	{
		{ "message", "Id must be positive.", "code", null },
		{ "message", "must be", "code", "" },
		{ "MESSAGE", "Id must be positive.", "Code", "50001" },
		// a number on SQL Server, spaces around a code (a char column) do not count.
		{ "message", null, "code", 50001 },
		{ "message", " ", "code", " 50001 " },
		// every given column is compared, also the second one of a name.
		{ "message", "Id must", "message", "positive." },
	};

	[Theory]
	[MemberData(nameof(MatchingExpects))]
	public void Error_ThatMatchesEveryGivenColumn_Passes(string column1, object? value1, string column2, object? value2)
	{
		ValidationResult? result = ValidateError([ActResult, Expect((column1, value1), (column2, value2)), ActResult]);

		Assert.NotNull(result);
		Assert.True(result.IsValid, result.Output);
	}

	[Theory]
	[InlineData("EXPECT", "Error")]
	[InlineData("Expect", " error ")]
	public void ExpectColumnAndValue_AnyCase_AreRecognized(string columnName, string value)
	{
		SqlResult expect = new(
			sqlColumns: [new SqlColumn(columnName, "..."), new SqlColumn("message", "...")],
			resultRows: [new SqlRow(value, "Id must be positive.")]
		);

		Assert.True(ValidateError([expect])?.IsValid);
	}

	[Theory]
	[InlineData("id must be positive.")]
	[InlineData("Id must be positive. ")]
	[InlineData("%must be%")]
	public void Message_IsComparedCharacterByCharacter(string message)
	{
		AssertFailed(
			$"""
			The test raised another error than the expected one:
			Expected message: {message}
			Actual message:   Id must be positive.
			Actual code:      50001
			""",
			ValidateError([Expect(("message", message))])
		);
	}

	[Fact]
	public void AnotherError_Fails_AndShowsBoth()
	{
		AssertFailed(
			"""
			The test raised another error than the expected one:
			Expected message: Id must be positive.
			Expected code:    50002
			Actual message:   Id must be positive.
			Actual code:      50001
			""",
			ValidateError([Expect(("code", 50002), ("message", "Id must be positive."))])
		);
	}

	[Fact]
	public void OneOfTwoMessages_IsNotInTheText_Fails_AndShowsBoth()
	{
		AssertFailed(
			"""
			The test raised another error than the expected one:
			Expected message: Id must
			Expected message: negative.
			Actual message:   Id must be positive.
			Actual code:      50001
			""",
			ValidateError([Expect(("message", "Id must"), ("message", "negative."))])
		);
	}

	[Fact]
	public void ErrorWithoutExpect_IsLeftToTheCaller()
	{
		Assert.Null(ValidateError([]));
		Assert.Null(ValidateError([ActResult]));
	}

	[Fact]
	public void ErrorWithMisspelledExpect_ShowsTheErrorAndAHint()
	{
		SqlResult misspelled = new(
			sqlColumns: [new SqlColumn("expected", "..."), new SqlColumn("message", "...")],
			resultRows: [new SqlRow("error", "Id must be positive.")]
		);
		SqlResult misplaced = new(
			sqlColumns: [new SqlColumn("message", "..."), new SqlColumn("expect", "...")],
			resultRows: [new SqlRow("Id must be positive.", "error")]
		);

		AssertFailed(
			$"""
			message of the exception
			A result set with the value 'error' looks like an expect result set, but its first column is named 'expected'. If it is the expected error, name the column 'expect': {Example}.
			""",
			ValidateError([misspelled])
		);
		AssertFailed(
			"""
			message of the exception
			A result set has a column 'expect', but it is column 2. It must be the first column of its result set.
			""",
			ValidateError([misplaced])
		);
	}

	[Theory]
	[InlineData(null, null)]
	[InlineData("", " ")]
	public void EmptyExpect_Fails_WithTheLineToPaste(string? message, string? code)
	{
		AssertFailed(
			"""
			The 'expect' result set gives neither 'message' nor 'code', so any error would pass the test.
			The test raised this error:
			Message: Id must be positive.
			Code:    50001
			To expect it, write:
			select 'error' as expect, 'Id must be positive.' as message;
			""",
			ValidateError([Expect(("message", message), ("code", code))])
		);
	}

	[Theory]
	[InlineData("It's wrong.", nameof(DbProvider.MsSql), "'It''s wrong.' as message")]
	[InlineData("It's wrong.", nameof(DbProvider.PostgreSql), "'It''s wrong.' as message")]
	// without N SQL Server turns the characters that the code page of the database does not have into '?'.
	[InlineData("\u0418\u043C\u044F", nameof(DbProvider.MsSql), "N'\u0418\u043C\u044F' as message")]
	[InlineData("\u0418\u043C\u044F", nameof(DbProvider.PostgreSql), "'\u0418\u043C\u044F' as message")]
	// one line of several: the line ends of the file may be others than those of the text.
	[InlineData("\r\nfirst\r\nsecond", nameof(DbProvider.MsSql), "'first' as message")]
	// no text to give.
	[InlineData("", nameof(DbProvider.MsSql), "'50001' as code")]
	public void EmptyExpect_LineToPaste_IsValidSql(string textToExpect, string provider, string expectedColumn)
	{
		ValidationResult? result = ValidateError([Expect()], textToExpect: textToExpect, provider: Enum.Parse<DbProvider>(provider));

		Assert.NotNull(result);
		Assert.False(result.IsValid);
		Assert.EndsWith($"select 'error' as expect, {expectedColumn};", result.Output);
	}

	[Fact]
	public void EmptyExpect_LineWithAPartOfTheText_SaysWhy()
	{
		AssertFailed(
			"""
			The 'expect' result set gives neither 'message' nor 'code', so any error would pass the test.
			The test raised this error:
			Message: permission denied for database dblive--1f0c
			Code:    42501
			The line below has only a part of the text: the whole text can name the test database, which has another name on the next run.
			To expect it, write:
			select 'error' as expect, 'permission denied for database' as message;
			""",
			ValidateError(
				[Expect()],
				message: "permission denied for database dblive--1f0c",
				code: "42501",
				textToExpect: "permission denied for database",
				provider: DbProvider.PostgreSql
			)
		);
	}

	[Theory]
	// the whole text, without the line end after it.
	[InlineData("Id must be positive.\r\n", "Id must be positive.\r\n")]
	// the line has the code and no text.
	[InlineData("DbLive--1f0c", "")]
	public void EmptyExpect_LineWithoutAPartOfTheText_DoesNotSayWhy(string message, string textToExpect)
	{
		ValidationResult? result = ValidateError([Expect()], message: message, textToExpect: textToExpect);

		Assert.NotNull(result);
		Assert.Contains("To expect it, write:", result.Output);
		Assert.DoesNotContain("only a part of the text", result.Output);
	}

	[Fact]
	public void EmptyExpect_ErrorOfTheCall_HasNoLineToPaste()
	{
		AssertFailed(
			"""
			The 'expect' result set gives neither 'message' nor 'code', so any error would pass the test.
			The test raised this error:
			Message: Could not find stored procedure 'dbo.AddOrdr'.
			Code:    2812
			It seems to come from the call itself and not from the code under test: check the name, the parameters and the types of their values. If it is the error to expect, give a part of its text as 'message'.
			""",
			ValidateError([Expect()], message: "Could not find stored procedure 'dbo.AddOrdr'.", code: "2812", isErrorOfCall: true)
		);
	}

	[Fact]
	public void NoError_Fails()
	{
		ValidationResult result = new UnitTestResultChecker().ValidateTestResult([Expect(("message", "Id must be positive.")), ActResult]);

		AssertFailed("Expected an error, but the test ran without one.", result);
	}

	[Fact]
	public void NoError_EmptyExpect_Fails_WithAnExample()
	{
		ValidationResult result = new UnitTestResultChecker().ValidateTestResult([Expect(), ActResult]);

		AssertFailed(
			"The 'expect' result set gives neither 'message' nor 'code', so any error would pass the test. The test ran without one. "
			+ $"Give the error to expect, for example: {Example}.",
			result
		);
	}

	public static TheoryData<string> Mistakes => [.. MistakeCases.Keys];

	private static readonly SqlResult AssertMark = new([new SqlColumn("assert", "...")], [new SqlRow("no-error")]);

	private static readonly Dictionary<string, (SqlResult[] Results, string Message)> MistakeCases = new()
	{
		["expect and assert"] = (
			[Expect(("message", "x")), ActResult, AssertMark],
			"The test has both 'expect' and 'assert'. A test that expects an error has only 'expect', before the act: nothing after the error runs. "
			+ "Remove one of them."
		),
		["two expects"] = ([Expect(("message", "x")), Expect(("message", "y"))], "Just one 'expect' result set is allowed."),
		["two rows"] = (
			[new SqlResult([new SqlColumn("expect", "..."), new SqlColumn("message", "...")], [new SqlRow("error", "x"), new SqlRow("error", "y")])],
			"The 'expect' result set has 2 rows. It has one row, for the one error that the act raises."
		),
		["no rows"] = (
			[new SqlResult([new SqlColumn("expect", "...")], [])],
			$"The 'expect' result set has no rows. Example: {Example}. A column of the act with this name needs another alias."
		),
		// a test of an act that returns a column of this name, which passed before DbLive had 'expect'.
		["column of the act"] = (
			[
				new SqlResult([new SqlColumn("Expect", "int")], [new SqlRow(5)]),
				AssertMark,
				new SqlResult([new SqlColumn("Expect", "int")], [new SqlRow(5)])
			],
			$"Unknown expect value '5'. The only value is 'error': {Example}. A column of the act with this name needs another alias."
		),
		["misspelled message"] = (
			[Expect(("mesage", "x"), ("code", "50001"))],
			"The 'expect' result set has a column 'mesage'. Its columns are 'expect', 'message' and 'code'."
		),
		["message without an alias"] = (
			[Expect(("", "x"))],
			"The 'expect' result set has a column without a name. Its columns are 'expect', 'message' and 'code'."
		),
	};

	[Theory]
	[MemberData(nameof(Mistakes))]
	public void Mistake_Fails_WithAndWithoutAnError(string name)
	{
		(SqlResult[] results, string message) = MistakeCases[name];

		InvalidAssertException ex = Assert.Throws<InvalidAssertException>(() => new UnitTestResultChecker().ValidateTestResult([.. results]));
		Assert.Equal(message, ex.Message);

		AssertFailed(
			$"""
			{message}
			The test raised this error:
			Message: Id must be positive.
			Code:    50001
			""",
			ValidateError(results)
		);
	}
}
