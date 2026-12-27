namespace DbLive.Project;

/// <summary>
/// A file of the migration tests, by its name alone: a test (<c>007.phones-moved.test.sql</c>) or the data of the tests of its version
/// (<c>007.setup.test.sql</c>).
/// </summary>
[ExcludeFromCodeCoverage]
internal sealed record MigrationTestFileInfo
{
	public required long Version { get; init; }

	/// <summary>
	/// The part of the name between the version and <c>.test.sql</c>: <c>phones-moved</c>, or <c>setup</c>.
	/// </summary>
	public required string Name { get; init; }

	public required string RelativePath { get; init; }

	/// <summary>
	/// The data of the tests of its version, not a test.
	/// </summary>
	public required bool IsSetup { get; init; }
}
