namespace DbLive;

/// <summary>
/// A version of the Migrations folder has a breaking script, a settings file or a test but no migration script. To drop an old version
/// of a code object, use a breaking script of the Code folder instead. A migration named <c>005.phones.test.sql</c> is a test since
/// 3.0.0: the message has its new name. Nothing ran.
/// </summary>
[ExcludeFromCodeCoverage]
public sealed class MigrationItemMustExistsException : Exception
{
	/// <param name="migrationVersion">The version.</param>
	/// <param name="relativePaths">All files of the version.</param>
	/// <param name="possibleMigration">A test that may be the migration under a name of DbLive 2, and the name that makes it one again.</param>
	internal MigrationItemMustExistsException(
		long migrationVersion,
		IReadOnlyList<string> relativePaths,
		(string RelativePath, string ScriptName)? possibleMigration = null
	)
		: base(
			$"Migration version {migrationVersion} has no migration script, only "
			+ string.Join(", ", relativePaths.Select(p => $"'{p}'"))
			+ ". Add the migration script of this version, or fix the version in the names of these files. "
			+ "To drop an old version of a code object, use a breaking script of the Code folder instead."
			+ (possibleMigration is (string relativePath, string scriptName)
				? $" '{relativePath}' is a test by its name: if it is the migration, name it '{scriptName}'. "
					+ "An applied migration is found by its version, so the new name changes nothing in the database."
				: "")
		)
	{
		MigrationVersion = migrationVersion;
		RelativePaths = relativePaths;
	}

	/// <summary>
	/// The relative paths of the files of the version: its breaking script, settings files and tests.
	/// </summary>
	public IReadOnlyList<string> RelativePaths { get; private set; }

	internal long MigrationVersion { get; private set; }
}
