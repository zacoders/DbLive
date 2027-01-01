namespace DbLive;

/// <summary>
/// Files of the project have names that DbLive does not recognize, such as <c>007.b.drop-phone.sql</c>, <c>Code/GetUser.tests.sql</c>
/// or <c>AfterDeploy/statuses.test.sql</c>. The type of a file is the last part of its name and a full word:
/// <c>007.drop-phone.breaking.sql</c>, <c>GetUser.test.sql</c>. Read as something else, a breaking script would run with the release and
/// a test would leave its rows in the database. The message lists the files of all folders, each with its right name. Nothing ran.
/// </summary>
[ExcludeFromCodeCoverage]
public sealed class InvalidScriptNamesException : Exception
{
	/// <param name="files">The files, each with what is wrong with its name and the right one.</param>
	/// <param name="hasMigrations">Whether files of the Migrations folder are among them.</param>
	internal InvalidScriptNamesException(IReadOnlyList<(string RelativePath, string Problem)> files, bool hasMigrations)
		: base(
			$"{files.Count} file(s) have a name that DbLive does not recognize. Rename them:"
			+ string.Concat(files.Select(f => $"{Environment.NewLine}- '{f.RelativePath}': {f.Problem}"))
			+ (hasMigrations
				? $"{Environment.NewLine}An applied script of the Migrations folder is found by its version and type, so a new name changes nothing in the database."
				: "")
		)
	{
		RelativePaths = [.. files.Select(f => f.RelativePath)];
	}

	/// <summary>
	/// The relative paths of all these files.
	/// </summary>
	public IReadOnlyList<string> RelativePaths { get; private set; }
}
