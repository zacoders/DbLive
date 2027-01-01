namespace DbLive.Tests.Deployers.Migrations;

public class MigrationsDeployerTests
{
	private const string AppliedMessage = "Applied migrations in target database: {AppliedCount}, the latest {LatestAppliedVersion}.";
	private const string ToApplyMessage = "Migrations to apply: {ToApplyCount}.";

	static Migration NewMigration(long version) =>
		new()
		{
			Version = version,
			Items = []
		};

	[Fact]
	public async Task GetMigrationsToApply()
	{
		MockSet mockSet = new();

		MigrationsDeployer deploy = mockSet.CreateUsingMocks<MigrationsDeployer>();

		ProjectSnapshot project = ProjectSnapshots.Empty with
		{
			Migrations = [
				NewMigration(1),
				NewMigration(2),
				NewMigration(3),
				NewMigration(4)
			]
		};

		mockSet.DbLiveDA.GetAppliedMigrationVersionsAsync()
			.Returns([1L, 2L]);

		Migration[] migrations = (await deploy.GetMigrationsToApplyAsync(project)).ToArray();

		Assert.Equal(2, migrations.Length);
		Assert.Equal(3, migrations[0].Version);
		Assert.Equal(4, migrations[1].Version);
	}


	[Fact]
	public async Task DeployMigrations()
	{
		// Arrange
		MockSet mockSet = new();

		MigrationsDeployer deploy = mockSet.CreateUsingMocks<MigrationsDeployer>();

		ProjectSnapshot project = ProjectSnapshots.Empty with
		{
			Migrations = [
				NewMigration(1),
				NewMigration(2),
				NewMigration(3)
			]
		};

		mockSet.DbLiveDA.GetAppliedMigrationVersionsAsync().Returns(Array.Empty<long>());

		DeployParameters deployParams = DeployParameters.Default;

		// Act
		await deploy.DeployAsync(project, deployParams);

		// Assert
		await mockSet.MigrationVersionDeployer.Received(3)
			.DeployAsync(Arg.Any<Migration>());
	}


	[Fact]
	public async Task DeployMigrations_Empty_Migrations_Folder()
	{
		// Arrange
		MockSet mockSet = new();

		MigrationsDeployer deploy = mockSet.CreateUsingMocks<MigrationsDeployer>();

		ProjectSnapshot project = ProjectSnapshots.Empty;

		mockSet.DbLiveDA.GetAppliedMigrationVersionsAsync().Returns(Array.Empty<long>());

		DeployParameters deployParams = DeployParameters.Default;

		// Act
		await deploy.DeployAsync(project, deployParams);

		// Assert
		mockSet.Logger.Received(1).Information("No migrations to apply.");
		await mockSet.MigrationVersionDeployer.DidNotReceive()
			.DeployAsync(Arg.Any<Migration>());
	}


	[Fact]
	public async Task Logs_none_and_the_count_to_apply_for_a_database_without_applied_migrations()
	{
		MockSet mockSet = new();
		MigrationsDeployer deploy = mockSet.CreateUsingMocks<MigrationsDeployer>();
		ProjectSnapshot project = ProjectSnapshots.Empty with { Migrations = [NewMigration(1), NewMigration(2), NewMigration(3)] };
		mockSet.DbLiveDA.GetAppliedMigrationVersionsAsync().Returns(Array.Empty<long>());

		await deploy.DeployAsync(project, DeployParameters.Default);

		mockSet.Logger.Received(1).Information("Applied migrations in target database: none.");
		mockSet.Logger.Received(1).Information(ToApplyMessage, 3);
	}


	[Fact]
	public async Task Logs_the_count_and_the_latest_version_of_the_applied_migrations()
	{
		MockSet mockSet = new();
		MigrationsDeployer deploy = mockSet.CreateUsingMocks<MigrationsDeployer>();
		// 20260201000000 comes from a branch merged later: lower than the latest applied version, and still applied.
		ProjectSnapshot project = ProjectSnapshots.Empty with
		{
			Migrations = [NewMigration(20260101000000), NewMigration(20260201000000), NewMigration(20260301000000), NewMigration(20260401000000)]
		};
		// not in order: the query of the database has no order by.
		mockSet.DbLiveDA.GetAppliedMigrationVersionsAsync().Returns([20260301000000, 20260101000000]);

		await deploy.DeployAsync(project, DeployParameters.Default);

		mockSet.Logger.Received(1).Information(AppliedMessage, 2, 20260301000000);
		mockSet.Logger.Received(1).Information(ToApplyMessage, 2);
		mockSet.Logger.DidNotReceive().Information("No migrations to apply.");
	}


	[Fact]
	public async Task Logs_the_applied_migrations_when_there_is_nothing_to_apply()
	{
		MockSet mockSet = new();
		MigrationsDeployer deploy = mockSet.CreateUsingMocks<MigrationsDeployer>();
		ProjectSnapshot project = ProjectSnapshots.Empty with { Migrations = [NewMigration(1), NewMigration(2)] };
		mockSet.DbLiveDA.GetAppliedMigrationVersionsAsync().Returns([1L, 2L]);

		await deploy.DeployAsync(project, DeployParameters.Default);

		mockSet.Logger.Received(1).Information(AppliedMessage, 2, 2L);
		mockSet.Logger.Received(1).Information("No migrations to apply.");
		mockSet.Logger.DidNotReceive().Information(ToApplyMessage, Arg.Any<int>());
	}


	[Fact]
	public async Task DeployMigrations_DoNotDeployMigrations()
	{
		// Arrange
		MockSet mockSet = new();

		MigrationsDeployer deploy = mockSet.CreateUsingMocks<MigrationsDeployer>();

		ProjectSnapshot project = ProjectSnapshots.Empty with
		{
			Migrations = [
				NewMigration(1),
				NewMigration(2),
				NewMigration(2),
				NewMigration(3)
			]
		};

		DeployParameters deployParams = DeployParameters.Default with { DeployMigrations = false };

		// Act
		await deploy.DeployAsync(project, deployParams);

		// Assert
		await mockSet.MigrationVersionDeployer.DidNotReceive()
			.DeployAsync(Arg.Any<Migration>());
	}


	[Fact]
	public async Task DeployVersion_saves_migration_item()
	{
		// Arrange
		MockSet mockSet = new();
		MigrationVersionDeployer deployer = mockSet.CreateUsingMocks<MigrationVersionDeployer>();

		MigrationItem migrationItem = new()
		{
			MigrationItemType = MigrationItemType.Migration,
			FileData = GetFileData("005.migration.sql", "-- content")
		};

		var migration = new Migration
		{
			Version = 5,
			Items = new Dictionary<MigrationItemType, MigrationItem>
			{
				[MigrationItemType.Migration] = migrationItem
			}
		};

		// Act
		await deployer.DeployAsync(migration);

		// Assert
		await mockSet.MigrationItemDeployer.Received(1)
			.DeployAsync(5, migrationItem, new MigrationItemSettings());
	}


	private static FileData GetFileData(string relativePath, string content)
	{
		return new FileData
		{
			Content = content,
			RelativePath = relativePath
		};
	}
}