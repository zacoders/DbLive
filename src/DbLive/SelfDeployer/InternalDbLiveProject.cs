
namespace DbLive.SelfDeployer;

internal class InternalDbLiveProject(
		IInternalScriptSource _scriptSource
	) : IInternalDbLiveProject
{
	public async Task<IReadOnlyList<InternalMigration>> GetMigrationsAsync()
	{
		IReadOnlyList<string> migrationFiles = _scriptSource.GetFiles();

		// otherwise the self-deployer deploys nothing, and the deployment fails later without the dblive schema.
		if (migrationFiles.Count == 0)
		{
			throw new InternalException($"DbLive's own scripts are not embedded in {_scriptSource.Location}.");
		}

		List<InternalMigration> migrations = [];

		foreach (ScriptFile file in ScriptFileNameParser.Parse(ScriptFolder.Migrations, migrationFiles))
		{
			if (file.Problem is not null)
			{
				throw new InternalException($"DbLive's own script {file.RelativePath} has an invalid name: {file.Problem}");
			}

			InternalMigration migrationItem = new()
			{
				Version = file.Version,
				Name = file.Name,
				FileData = await _scriptSource.ReadFileDataAsync(file.RelativePath).ConfigureAwait(false)
			};

			migrations.Add(migrationItem);
		}

		// sort by version to ensure stable order
		return migrations.OrderBy(m => m.Version).ToList().AsReadOnly();
	}
}
