namespace DbLive.Project;

/// <summary>
/// A test of a migration, <c>007.phones-moved.test.sql</c>: it checks what migration 7 did to the rows of <c>007.setup.test.sql</c>.
/// Not a <see cref="TestItem"/>: it needs a database of its own, at the version before its migration, so the runner of the SQL tests
/// must not get it by mistake.
/// </summary>
[ExcludeFromCodeCoverage]
internal sealed class MigrationTestItem
{
	/// <summary>
	/// The version of the tested migration.
	/// </summary>
	public required long Version { get; init; }

	/// <summary>
	/// The file name: <c>007.phones-moved.test.sql</c>.
	/// </summary>
	public required string Name { get; init; }

	/// <summary>
	/// The check, a SQL test: it runs after the migration.
	/// </summary>
	public required FileData FileData { get; init; }

	/// <summary>
	/// The data, <c>007.setup.test.sql</c>: it runs before the migration. All tests of the version have the same one.
	/// </summary>
	public required FileData SetupFileData { get; init; }
}
