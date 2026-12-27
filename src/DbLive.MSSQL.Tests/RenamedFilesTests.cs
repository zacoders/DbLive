using DbLive.Adapter;
using System.Text.RegularExpressions;

namespace DbLive.MSSQL.Tests;

/// <summary>
/// The upgrade of a project of DbLive 2 to the names of 3.0.0: the error, its renames, and a deployment that runs nothing again.
/// </summary>
public partial class RenamedFilesTests(SqlServerIntegrationFixture fixture, ITestOutputHelper output)
	: SqlServerDbTests(fixture, output)
{
	// each script leaves a row, so a second run shows.
	private static readonly IReadOnlyList<(string OldPath, string NewPath, string Content)> _files =
	[
		("Migrations/001.m.users.sql", "Migrations/001.users.sql", "create table dbo.log ( script nvarchar(50) not null ); insert into dbo.log values ('001');"),
		("Migrations/001.m.s.json", "Migrations/001.users.settings.json", """{ "TransactionWrapLevel": "None" }"""),
		("Migrations/Old/002.sql", "Migrations/Old/002.migration.sql", "insert into dbo.log values ('002');"),
		("Migrations/003.dbo.log.sql", "Migrations/003.dbo-log.sql", "insert into dbo.log values ('003');"),
		("Migrations/003.b.sql", "Migrations/003.breaking.sql", "insert into dbo.log values ('003 breaking');"),
		("Migrations/003.b.s.json", "Migrations/003.breaking.settings.json", """{ "Timeout": "00:05:00" }"""),
		("Code/get_log.sql", "Code/get_log.sql", "create or alter view dbo.get_log as select script from dbo.log;"),
		("Code/get_log.b.sql", "Code/get_log.breaking.sql", "drop view if exists dbo.get_log_v1;"),
		("Code/t.get_log.sql", "Code/get_log.test.sql", "select 1; select 'rows' as assert; select 1;"),
	];

	/// <summary>The rows of the scripts, and when DbLive applied each file.</summary>
	private const string StateQuery = """
		select script from dbo.log
		union all
		select concat( version, ' ', item_type, ' ', status, ' ', convert(nvarchar(30), applied_utc, 126) ) from dblive.migration
		union all
		select concat( relative_path, ' ', convert(nvarchar(30), applied_utc, 126) ) from dblive.code where relative_path = 'code/get_log.sql'
		""";

	[Fact]
	public async Task Files_applied_under_the_names_of_DbLive_2_do_not_run_again_under_their_new_names()
	{
		DeployParameters withBreaking = new() { DeployBreaking = true };

		using TempProject applied = CreateProject(_files.Select(f => (f.NewPath, f.Content)));
		await using DbLiveBuilder builder = CreateBuilder(applied);
		await builder.CreateDeployer().DeployAsync(withBreaking);

		// the rows as DbLive 2 writes them.
		IDbLiveDA da = builder.GetRequiredService<IDbLiveDA>();
		foreach ((string oldPath, string newPath, _) in _files)
		{
			foreach (string table in new[] { "migration", "code" })
			{
				await da.ExecuteSqlAsync($"update dblive.{table} set relative_path = '{oldPath.ToLowerInvariant()}' where relative_path = '{newPath.ToLowerInvariant()}';");
			}
		}

		List<string> state = await da.ListAsync(StateQuery);
		// four scripts, the four of them with two settings files, a code file.
		Assert.Equal(4 + 6 + 1, state.Count);

		using TempProject project = CreateProject(_files.Select(f => (f.OldPath, f.Content)));
		await using DbLiveBuilder oldNames = CreateBuilder(project);

		InvalidScriptNamesException ex = await Assert.ThrowsAsync<InvalidScriptNamesException>(
			() => oldNames.CreateDeployer().DeployAsync(withBreaking)
		);
		Assert.Equal(state, await da.ListAsync(StateQuery));

		// what a user does with the message.
		foreach (Match line in WrongName().Matches(ex.Message))
		{
			string oldPath = Path.Combine(project.Path, line.Groups["path"].Value);
			File.Move(oldPath, Path.Combine(Path.GetDirectoryName(oldPath)!, line.Groups["name"].Value));
		}

		Assert.Equal(
			_files.Select(f => f.NewPath).Order(StringComparer.Ordinal),
			Directory.EnumerateFiles(project.Path, "*", SearchOption.AllDirectories)
				.Select(f => Path.GetRelativePath(project.Path, f).Replace('\\', '/'))
				.Order(StringComparer.Ordinal)
		);

		await using DbLiveBuilder newNames = CreateBuilder(project);
		await newNames.CreateDeployer().DeployAsync(withBreaking);

		Assert.Equal(state, await da.ListAsync(StateQuery));
	}

	private static TempProject CreateProject(IEnumerable<(string Path, string Content)> files)
	{
		TempProject project = new();
		foreach ((string path, string content) in files)
		{
			_ = project.AddFile(path, content);
		}
		return project;
	}

	// "- '<path>': ... '<new name>'", the first quoted name without a placeholder.
	[GeneratedRegex(@"^- '(?<path>[^']+)': .*?'(?<name>[^'<]+\.(?:sql|json))'", RegexOptions.Multiline)]
	private static partial Regex WrongName();
}
