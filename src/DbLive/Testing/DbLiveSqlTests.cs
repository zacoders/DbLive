using System.Reflection;

namespace DbLive.Testing;

/// <summary>
/// The SQL tests of a project, for the discovery of a test framework: one test case per test file.
/// </summary>
/// <example>
/// <code>
/// IEnumerable&lt;string&gt; testCases = DbLiveSqlTests.Get(typeof(MyDbMarker).Assembly).Select(test => test.RelativePath);
/// </code>
/// </example>
public static class DbLiveSqlTests
{
	/// <summary>
	/// Reads the SQL tests of the SQL project assembly: the files of the Tests folder, then the test files of the Code folder, then the
	/// tests of the migrations (<c>Migrations/007.phones-moved.test.sql</c>), each sorted by relative path. The files with test data
	/// (<c>setup.test.sql</c>) are not tests. Reads the embedded scripts only, without a database, so a static data source of a test
	/// framework can call it during discovery. A new test file appears after a build of the SQL project.
	/// <para>
	/// Pass each path to the tester of a <see cref="DbLiveTestDatabase"/>: a test of a migration runs in a new database of its own, which
	/// the tester of a <see cref="DbLiveBuilder"/> does not create.
	/// </para>
	/// </summary>
	/// <param name="projectAssembly">The SQL project assembly, the one the fixture builder deploys
	/// (<see cref="IDbLiveFixtureBuilder.GetProjectAssembly"/>).</param>
	/// <exception cref="ArgumentNullException"><paramref name="projectAssembly"/> is null.</exception>
	/// <exception cref="ScriptsNotEmbeddedException">The assembly has no embedded scripts.</exception>
	/// <remarks>An error of the project is thrown, as when a deployment loads it: an invalid <c>settings.json</c>
	/// (<see cref="InvalidProjectSettingsException"/>), a file outside the project folders (<see cref="FilesOutsideProjectFoldersException"/>)
	/// and the other checks of the project load. Let it fail the discovery: caught, it would end as a run with no SQL tests.</remarks>
	public static IReadOnlyList<SqlTestInfo> Get(Assembly projectAssembly)
	{
		ArgumentNullException.ThrowIfNull(projectAssembly);

		using DbLiveBuilder builder = new();

#pragma warning disable VSTHRD002 // Avoid problematic synchronous waits: the project load reads embedded resources, and every await in it has ConfigureAwait(false).

		IReadOnlyList<string> tests = GetPathsAsync(builder.SetProject(projectAssembly)).GetAwaiter().GetResult();

#pragma warning restore VSTHRD002

		string? sourceScriptsPath = GetSourceScriptsPath(projectAssembly);

		return
		[
			.. tests.Select(relativePath => new SqlTestInfo(
				relativePath,
				// the relative path uses '/', the full path for the IDE uses the OS separator.
				sourceScriptsPath is null ? null : Path.GetFullPath(Path.Combine(sourceScriptsPath, relativePath))
			))
		];
	}

	/// <summary>
	/// The relative paths of the SQL tests, in the order of <see cref="Get"/>. For the project of any builder, so also for the scripts
	/// of a folder, which the command-line tool runs.
	/// </summary>
	/// <param name="builder">With a project; it needs no provider and no connection.</param>
	internal static async Task<IReadOnlyList<string>> GetPathsAsync(DbLiveBuilder builder)
	{
		IDbLiveProject project = builder.CreateProject();

		return
		[
			.. (await project.GetTestsAsync().ConfigureAwait(false)).Select(test => test.FileData.RelativePath),
			.. (await project.GetMigrationTestsAsync().ConfigureAwait(false)).Select(test => test.FileData.RelativePath)
		];
	}

	/// <summary>
	/// The scripts folder in the source project, from the assembly metadata that the DbLive package adds:
	/// <c>ProjectDir</c> and <c>DbLiveScriptsFolder</c> (<c>Scripts</c> without it). Null without <c>ProjectDir</c>.
	/// </summary>
	internal static string? GetSourceScriptsPath(Assembly projectAssembly)
	{
		AssemblyMetadataAttribute[] metadata = [.. projectAssembly.GetCustomAttributes<AssemblyMetadataAttribute>()];

		return GetSourceScriptsPath(
			projectDir: metadata.FirstOrDefault(a => a.Key == "ProjectDir")?.Value,
			scriptsFolder: metadata.FirstOrDefault(a => a.Key == "DbLiveScriptsFolder")?.Value
		);
	}

	/// <param name="projectDir">The folder of the SQL project; null or empty when the assembly has no <c>ProjectDir</c> metadata.</param>
	/// <param name="scriptsFolder">Relative to the project, written in the .csproj with '\' or '/'.</param>
	internal static string? GetSourceScriptsPath(string? projectDir, string? scriptsFolder)
	{
		if (string.IsNullOrEmpty(projectDir))
		{
			return null;
		}

		string folder = string.IsNullOrEmpty(scriptsFolder)
			? "Scripts"
			: scriptsFolder.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);

		return Path.Combine(projectDir, folder);
	}
}
