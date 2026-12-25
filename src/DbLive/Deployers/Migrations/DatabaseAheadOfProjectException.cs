namespace DbLive;

/// <summary>
/// The database has applied migration versions that the project does not have: an older build is deployed,
/// or migration files were deleted from the project. The deployment stops before it changes anything.
/// </summary>
[ExcludeFromCodeCoverage]
public sealed class DatabaseAheadOfProjectException : Exception
{
	// the message names the first versions only: a deleted folder of old migrations is a list that hides what to do.
	private const int MaxVersionsInMessage = 20;

	internal DatabaseAheadOfProjectException(IReadOnlyList<long> versions)
		: base(
			$"The database has applied migration versions that the project does not have: {FormatVersions(versions)}. "
			+ "Either an older build is deployed: DbLive does not roll back a database, so roll back the application and keep the database, "
			+ "which serves the previous application until the breaking phase of the release runs (see \"Roll back a release\" in the DbLive docs). "
			+ "Or migration files were deleted from the project: restore them."
		)
	{
		Versions = versions;
	}

	/// <summary>
	/// The applied versions that the project does not have, in ascending order: all of them, also when the message names only the first ones.
	/// </summary>
	public IReadOnlyList<long> Versions { get; private set; }

	private static string FormatVersions(IReadOnlyList<long> versions)
	{
		string firstVersions = string.Join(", ", versions.Take(MaxVersionsInMessage));

		return versions.Count > MaxVersionsInMessage
			? $"{firstVersions} and {versions.Count - MaxVersionsInMessage} more"
			: firstVersions;
	}
}
