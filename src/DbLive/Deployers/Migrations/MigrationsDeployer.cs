namespace DbLive.Deployers.Migrations;

internal class MigrationsDeployer(
		ILogger _logger,
		IDbLiveDA _da,
		IMigrationVersionDeployer _migrationVersionDeployer
	) : IMigrationsDeployer
{
	private readonly ILogger _logger = _logger.ForContext(typeof(MigrationsDeployer));

	public async Task DeployAsync(ProjectSnapshot project, DeployParameters parameters)
	{
		if (!parameters.DeployMigrations)
		{
			return;
		}

		_logger.Information("Deploying migrations.");

		IReadOnlyList<Migration> migrationsToApply = await GetMigrationsToApplyAsync(project).ConfigureAwait(false);

		if (migrationsToApply.Count == 0)
		{
			_logger.Information("No migrations to apply.");
			return;
		}

		_logger.Information("Migrations to apply: {ToApplyCount}.", migrationsToApply.Count);

		foreach (Migration migration in migrationsToApply)
		{
			await _migrationVersionDeployer.DeployAsync(migration).ConfigureAwait(false);
		}
	}

	internal protected async Task<IReadOnlyList<Migration>> GetMigrationsToApplyAsync(ProjectSnapshot project)
	{
		HashSet<long> appliedVersions = (await _da.GetAppliedMigrationVersionsAsync().ConfigureAwait(false)).ToHashSet();

		LogAppliedMigrations(appliedVersions);

		return [.. project.Migrations.Where(m => !appliedVersions.Contains(m.Version)).OrderBy(m => m.Version)];
	}

	// a summary, not the list of versions: the list grows with the project, and dblive.migration has it.
	private void LogAppliedMigrations(HashSet<long> appliedVersions)
	{
		if (appliedVersions.Count == 0)
		{
			_logger.Information("Applied migrations in target database: none.");
			return;
		}

		_logger.Information(
			"Applied migrations in target database: {AppliedCount}, the latest {LatestAppliedVersion}.",
			appliedVersions.Count,
			appliedVersions.Max()
		);
	}
}
