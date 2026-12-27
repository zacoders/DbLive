namespace DbLive.Project;

/// <summary>
/// The names of the migration tests. They are fixed, <c>TestFilePatterns</c> does not change them: with a pattern of the project a
/// <c>.test.sql</c> file could be a migration, and its test rows would go to production.
/// </summary>
internal static class MigrationTestFileNameParser
{
	private const string SetupName = "setup";

	/// <summary>
	/// The test or the data of the tests that the file is by its name, <c>&lt;version&gt;.&lt;name&gt;.test.sql</c>. Null when it is
	/// another file: a script, a settings file, or a file with an invalid name (<see cref="FindInvalidName"/>).
	/// </summary>
	/// <exception cref="InvalidMigrationVersionException">The version of the file is not a number.</exception>
	public static MigrationTestFileInfo? GetTestFileInfo(string relativePath)
	{
		if (!TryGetParts(relativePath, out string[] parts) || parts.Length != 3 || !IsTest(parts[2]) || IsEmpty(parts[1]))
		{
			return null;
		}

		return new MigrationTestFileInfo
		{
			Version = MigrationFileNameParser.GetVersion(relativePath),
			Name = parts[1],
			RelativePath = relativePath,
			IsSetup = IsSetup(parts[1])
		};
	}

	/// <summary>
	/// What is wrong with a name that looks like the name of a test and is not one, with the right name. Null for every other file.
	/// Without it the file would be a migration or a breaking script, and test data in it would go to production.
	/// </summary>
	public static InvalidScriptName? FindInvalidName(string relativePath)
	{
		if (!TryGetParts(relativePath, out string[] parts) || parts.Length < 2)
		{
			return null;
		}

		string version = parts[0];
		bool isTest = IsTest(parts[^1]);
		bool isTests = parts[^1].Equals("tests", StringComparison.OrdinalIgnoreCase);

		// "005.tests.sql" is a migration with the name "tests"; "005.test.sql" is the type of a file without its name.
		if (!isTest && !(isTests && parts.Length > 2))
		{
			return null;
		}

		string[] names = [.. parts[1..^1].Where(name => !IsEmpty(name))];

		if (names.Length == 0)
		{
			return new InvalidScriptName(
				relativePath,
				$"a test needs a name: '{version}.<name>.test.sql', or '{version}.{SetupName}.test.sql' for the data of the tests. "
				+ $"If the file is the migration, name it '{version}.<name>.sql'."
			);
		}

		if (isTest && parts.Length == 3)
		{
			return null;
		}

		// no name for a migration here: test data renamed to a migration goes to production.
		if (names.Any(IsSetup))
		{
			return new InvalidScriptName(
				relativePath,
				$"the data of the tests of a version is one file for all of them, '{version}.{SetupName}.test.sql'."
			);
		}

		string breakingHint = IsBreaking(names[0]) && names.Length > 1
			? " A test runs before the breaking script of its version: a breaking script has no test."
			: "";

		return new InvalidScriptName(
			relativePath,
			$"a test is '{version}.<name>.test.sql', without a dot in its name: '{version}.{string.Join('-', names)}.test.sql'.{breakingHint} "
			+ $"If the file is not a test, name it '{GetScriptName(version, names, parts[^1])}'."
		);
	}

	/// <summary>
	/// The name that makes the file a script again, when its author did not mean a test: <c>005.phones.test.sql</c> →
	/// <c>005.phones-test.sql</c>, <c>005.b.test.sql</c> → <c>005.breaking.sql</c>. An applied script is found by its version and type,
	/// so the new name changes nothing in the database.
	/// </summary>
	public static string GetScriptName(MigrationTestFileInfo test) =>
		GetScriptName(MigrationFileNameParser.GetVersionPart(test.RelativePath), [test.Name], "test");

	private static string GetScriptName(string version, string[] names, string lastPart) =>
		IsBreaking(names[0]) ? $"{version}.breaking.sql"
		: IsMigration(names[0]) ? $"{version}.migration.sql"
		: $"{version}.{string.Join('-', names)}-{lastPart}.sql";

	/// <summary>
	/// The breaking script of its version by the type in the name, as the names of the scripts have it: <c>007.b.test.sql</c>.
	/// </summary>
	public static bool IsNamedAsBreaking(MigrationTestFileInfo test) => IsBreaking(test.Name);

	/// <summary>
	/// <c>007.b.test.sql</c>, <c>007.migration.test.sql</c>: a script with the name "test" until 3.0.0.
	/// </summary>
	public static bool IsNamedAsScript(MigrationTestFileInfo test) => IsBreaking(test.Name) || IsMigration(test.Name);

	private static bool TryGetParts(string relativePath, out string[] parts)
	{
		string fileName = Path.GetFileName(relativePath);

		// ignoring case, like the file patterns that found the file.
		if (!Path.GetExtension(fileName).Equals(".sql", StringComparison.OrdinalIgnoreCase))
		{
			parts = [];
			return false;
		}

		parts = Path.GetFileNameWithoutExtension(fileName).Split('.');
		return true;
	}

	private static bool IsEmpty(string part) => string.IsNullOrWhiteSpace(part);

	private static bool IsTest(string part) => part.Equals("test", StringComparison.OrdinalIgnoreCase);

	private static bool IsSetup(string part) => part.Equals(SetupName, StringComparison.OrdinalIgnoreCase);

	private static bool IsBreaking(string part) => MigrationFileNameParser.GetScriptType(part) == MigrationItemType.Breaking;

	private static bool IsMigration(string part) => MigrationFileNameParser.GetScriptType(part) == MigrationItemType.Migration;
}
