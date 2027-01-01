namespace DbLive;

/// <summary>
/// A file of the Migrations folder is an undo script or its settings file (<c>005.undo.sql</c>, <c>005.phones.undo.sql</c>,
/// <c>005.u.sql</c>, <c>005.undo.settings.json</c>). DbLive has no undo scripts: run as a migration, the file would undo its own version.
/// </summary>
[ExcludeFromCodeCoverage]
public sealed class UndoNotSupportedException : Exception
{
	/// <param name="relativePath">The path of the file.</param>
	/// <param name="migrationName">For a file that DbLive 2 took for a migration, <c>005.phones.undo.sql</c>: the name that keeps it one.</param>
	internal UndoNotSupportedException(string relativePath, string? migrationName = null)
		: base(
			$"{relativePath} is an undo script. DbLive does not support undo scripts and does not roll back a database: delete the file. "
			+ "To roll back a release, roll back the application and keep the database before the breaking phase runs, "
			+ "and fix a wrong migration with a new migration (see \"Roll back a release\" in the DbLive docs)."
			+ (migrationName is null ? "" : $" If the file is the migration of its version, do not delete it: name it '{migrationName}'.")
		)
	{
		RelativePath = relativePath;
	}

	/// <summary>
	/// The relative path of the undo file.
	/// </summary>
	public string RelativePath { get; private set; }
}
