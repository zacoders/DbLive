namespace DbLive;

/// <summary>
/// Files of the Migrations folder have names that look like the name of a migration test and are not one, such as
/// <c>007.setup.tests.sql</c> or <c>007.phones.old.test.sql</c>. Read as migrations, they would bring test data into production.
/// The message lists all of them, each with its right name. Nothing ran.
/// </summary>
[ExcludeFromCodeCoverage]
public sealed class InvalidScriptNamesException : Exception
{
	internal InvalidScriptNamesException(IReadOnlyList<InvalidScriptName> files)
		: base(
			$"{files.Count} file(s) have a name that DbLive does not recognize. Rename them:"
			+ string.Concat(files.Select(f => $"{Environment.NewLine}- '{f.RelativePath}': {f.Hint}"))
		)
	{
		RelativePaths = [.. files.Select(f => f.RelativePath)];
	}

	/// <summary>
	/// The relative paths of all these files.
	/// </summary>
	public IReadOnlyList<string> RelativePaths { get; private set; }
}
