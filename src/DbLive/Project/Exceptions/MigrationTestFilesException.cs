namespace DbLive;

/// <summary>
/// The files of the migration tests of a version do not fit together: a test without its data (<c>007.setup.test.sql</c>), the data
/// without a test (<c>007.&lt;name&gt;.test.sql</c>), or two files with the data. The message names the file to add or to remove, for
/// every version. Nothing ran.
/// </summary>
[ExcludeFromCodeCoverage]
public sealed class MigrationTestFilesException : Exception
{
	internal MigrationTestFilesException(IReadOnlyList<(IReadOnlyList<string> RelativePaths, string Problem)> problems)
		: base(
			"A test of a migration is two files, the data and the check, and a version has one file with the data:"
			+ string.Concat(problems.Select(p => $"{Environment.NewLine}- {p.Problem}"))
		)
	{
		RelativePaths = [.. problems.SelectMany(p => p.RelativePaths)];
	}

	/// <summary>
	/// The relative paths of the test files that the message is about.
	/// </summary>
	public IReadOnlyList<string> RelativePaths { get; private set; }
}
