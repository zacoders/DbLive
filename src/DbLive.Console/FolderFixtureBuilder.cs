using System.Reflection;

namespace DbLive.Tool;

/// <summary>
/// Gives every test database a new random name on the server of the connection string, as <c>PostgreSqlFixtureBuilder</c> and
/// <c>MsSqlFixtureBuilder</c> do, for the scripts of a folder.
/// </summary>
internal sealed class FolderFixtureBuilder(ToolProject project) : IDbLiveFixtureBuilder
{
	public Task<DbLiveBuilder> GetBuilderAsync() =>
		Task.FromResult(project.Provider.AddTo(new DbLiveBuilder())
			.SetDbConnection(project.Provider.ToTestDatabase(project.ConnectionString))
			.SetScriptsFolder(project.ScriptsPath));

	/// <summary>Only the discovery of a test framework calls it (<c>DbLive.xunit.v3</c>).</summary>
	public Assembly GetProjectAssembly() => throw new NotSupportedException("The scripts are in a folder, not in an assembly.");
}
