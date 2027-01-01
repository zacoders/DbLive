namespace DbLive.Testing;

/// <summary>
/// A SQL test of the project, from <see cref="DbLiveSqlTests.Get"/>: one test case of a test framework.
/// </summary>
public sealed class SqlTestInfo
{
	internal SqlTestInfo(string relativePath, string? sourceFilePath)
	{
		RelativePath = relativePath;
		SourceFilePath = sourceFilePath;
	}

	/// <summary>
	/// The relative path of the test file in the scripts folder, with <c>/</c> on every OS: <c>Tests/Orders/select-order.test.sql</c>.
	/// The name of the test case; pass it to <see cref="IDbLiveTester.RunTestAsync"/>.
	/// </summary>
	public string RelativePath { get; }

	/// <summary>
	/// The full path of the <c>.sql</c> file in the source project, for "Go to source" in the IDE:
	/// <c>&lt;ProjectDir&gt;/&lt;DbLiveScriptsFolder&gt;/&lt;relative path&gt;</c> from the metadata that the DbLive package writes into
	/// the SQL project assembly. Null when the assembly has no <c>ProjectDir</c> metadata. The file need not exist on the machine
	/// that runs the tests.
	/// </summary>
	public string? SourceFilePath { get; }

	/// <summary>
	/// The relative path: the name of the test case where a test framework shows the argument of a data-driven test.
	/// </summary>
	public override string ToString() => RelativePath;
}
