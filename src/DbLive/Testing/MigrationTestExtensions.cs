namespace DbLive.Testing;

internal static class MigrationTestExtensions
{
	/// <summary>
	/// The test of a migration by its relative path, found as a SQL test is: ignoring case, with <c>\</c> as <c>/</c>. Null when the path
	/// is another file or no file.
	/// </summary>
	public static async Task<MigrationTestItem?> FindMigrationTestAsync(this IDbLiveProject project, string relativePath)
	{
		string path = relativePath.Replace('\\', '/');

		IReadOnlyList<MigrationTestItem> tests = await project.GetMigrationTestsAsync().ConfigureAwait(false);

		return tests.FirstOrDefault(t => t.FileData.RelativePath.Equals(path, StringComparison.OrdinalIgnoreCase));
	}
}
