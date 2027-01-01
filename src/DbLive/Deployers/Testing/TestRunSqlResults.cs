namespace DbLive.Deployers.Testing;

internal class TestRunSqlResults
{
	public required AssertInfo AssertInfo { get; init; }

	/// <summary>The assert value as the test wrote it, for the messages: <see cref="AssertInfo"/> has <c>single-row</c> as a row count.</summary>
	public required string AssertValue { get; init; }

	public List<SqlResult> ActualResults { get; set; } = [];

	public List<SqlResult> ExpectedResults { get; set; } = [];
}
