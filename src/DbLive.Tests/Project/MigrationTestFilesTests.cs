namespace DbLive.Tests.Project;

/// <summary>
/// The files of the migration tests: their names, the version that binds them to a migration, the pair of the data and the test.
/// </summary>
public class MigrationTestFilesTests
{
	[Fact]
	public async Task Tests_of_a_version_share_its_data_and_are_not_a_part_of_the_migration()
	{
		DbLiveProject project = CreateProject(source => source
			.AddFile("Migrations/006.migration.sql")
			.AddFile("Migrations/007.breaking.sql")
			.AddFile("Migrations/007.migration.sql")
			.AddFile("Migrations/007.setup.test.sql", "-- data")
			.AddFile("Migrations/007.phones-moved.test.sql", "-- moved")
			.AddFile("Migrations/007.old-app-writes-are-synced.test.sql", "-- synced"));

		IReadOnlyList<MigrationTestItem> tests = await project.GetMigrationTestsAsync();

		Assert.Equal(["Migrations/007.old-app-writes-are-synced.test.sql", "Migrations/007.phones-moved.test.sql"], tests.Select(t => t.FileData.RelativePath));
		Assert.Equal(["-- synced", "-- moved"], tests.Select(t => t.FileData.Content));
		Assert.All(tests, test =>
		{
			Assert.Equal(7, test.Version);
			Assert.Equal("-- data", test.SetupFileData.Content);
		});
		Assert.Equal("007.phones-moved.test.sql", tests[1].Name);

		IReadOnlyList<Migration> migrations = await project.GetMigrationsAsync();

		Assert.Equal([6, 7], migrations.Select(m => m.Version));
		Assert.Equal(
			["Migrations/007.breaking.sql", "Migrations/007.migration.sql"],
			migrations[1].Items.Values.Select(i => i.FileData.RelativePath)
		);
		Assert.Empty(await project.GetTestsAsync());
	}

	[Fact]
	public async Task Version_binds_the_files_in_any_folder_and_with_any_leading_zeros_ignoring_case()
	{
		DbLiveProject project = CreateProject(source => source.AddFiles(
			"Migrations/Old/007.migration.sql",
			"Migrations/tests/7.SETUP.Test.sql",
			"Migrations/0007.phones-moved.TEST.SQL"
		));

		MigrationTestItem test = Assert.Single(await project.GetMigrationTestsAsync());

		Assert.Equal(7, test.Version);
		Assert.Equal("Migrations/0007.phones-moved.TEST.SQL", test.FileData.RelativePath);
		Assert.Equal("Migrations/tests/7.SETUP.Test.sql", test.SetupFileData.RelativePath);
	}

	[Fact]
	public async Task Test_file_patterns_of_the_project_do_not_change_the_names()
	{
		MockSet mockSet = new();
		mockSet.SettingsAccessor.GetProjectSettingsAsync().Returns(new DbLiveSettings { TestFilePatterns = ["*.spec.sql"] });
		mockSet.ScriptSource.AddFiles("Migrations/007.migration.sql", "Migrations/007.setup.test.sql", "Migrations/007.phones.test.sql");

		_ = Assert.Single(await mockSet.CreateUsingMocks<DbLiveProject>().GetMigrationTestsAsync());
	}

	[Fact]
	public async Task Version_of_a_test_is_validated_as_the_one_of_a_migration()
	{
		MockSet mockSet = new();
		mockSet.SettingsAccessor.GetProjectSettingsAsync().Returns(new DbLiveSettings { EnforceTimestampVersion = true });
		mockSet.ScriptSource.AddFiles(
			"Migrations/20240101000000.migration.sql",
			"Migrations/20240101000000.setup.test.sql",
			"Migrations/20240101000000.phones.test.sql"
		);
		DbLiveProject project = mockSet.CreateUsingMocks<DbLiveProject>();

		_ = await project.GetMigrationTestsAsync();
		_ = await project.GetMigrationsAsync();

		mockSet.MigrationVersionValidator.Received(1).Validate("Migrations/20240101000000.migration.sql");
		mockSet.MigrationVersionValidator.Received(1).Validate("Migrations/20240101000000.setup.test.sql");
		mockSet.MigrationVersionValidator.Received(1).Validate("Migrations/20240101000000.phones.test.sql");
	}

	[Fact]
	public async Task Deployment_does_not_read_the_content_of_the_tests()
	{
		MockSet mockSet = new();
		mockSet.ScriptSource.AddFiles("Migrations/007.migration.sql", "Migrations/007.setup.test.sql", "Migrations/007.phones.test.sql");

		_ = await mockSet.CreateUsingMocks<DbLiveProject>().GetMigrationsAsync();

		Assert.Equal(1, mockSet.ScriptSource.ReadCount("Migrations/007.migration.sql"));
		Assert.Equal(0, mockSet.ScriptSource.ReadCount("Migrations/007.setup.test.sql"));
		Assert.Equal(0, mockSet.ScriptSource.ReadCount("Migrations/007.phones.test.sql"));
	}

	// each name with the one that the message suggests; version 7 has a migration in one run and none in the other.
	[Theory]
	[InlineData("007.phones.tests.sql", "'007.phones.test.sql'", "'007.phones-tests.sql'")]
	[InlineData("007.setup.tests.sql", "'007.setup.test.sql'", null)]
	[InlineData("007.phones.setup.test.sql", "'007.setup.test.sql'", null)]
	[InlineData("007.b.setup.test.sql", "'007.setup.test.sql'", null)]
	[InlineData("007.breaking.setup.tests.sql", "'007.setup.test.sql'", null)]
	[InlineData("007.breaking.dropped.test.sql", "'007.breaking-dropped.test.sql'", "'007.breaking.sql'")]
	[InlineData("007.m.phones.test.sql", "'007.m-phones.test.sql'", "'007.migration.sql'")]
	[InlineData("007.dbo.Users.test.sql", "'007.dbo-Users.test.sql'", "'007.dbo-Users-test.sql'")]
	[InlineData("007.Phones.Old.TESTS.SQL", "'007.Phones-Old.test.sql'", "'007.Phones-Old-TESTS.sql'")]
	[InlineData("007.test.sql", "'007.<name>.test.sql'", "'007.<name>.sql'")]
	[InlineData("007..test.sql", "'007.<name>.test.sql'", "'007.<name>.sql'")]
	public async Task Wrong_name_of_a_test_is_an_error_with_the_right_one(string fileName, string testName, string? scriptName)
	{
		foreach (string[] otherFiles in new string[][] { [], ["Migrations/007.migration.sql"] })
		{
			DbLiveProject project = CreateProject(source => source.AddFile($"Migrations/{fileName}").AddFiles(otherFiles));

			InvalidScriptNamesException ex = await Assert.ThrowsAsync<InvalidScriptNamesException>(project.GetMigrationsAsync);

			Assert.Equal([$"Migrations/{fileName}"], ex.RelativePaths);
			Assert.Contains(testName, ex.Message);
			if (scriptName is not null)
			{
				Assert.Contains($"name it {scriptName}.", ex.Message);
			}
			else
			{
				// test data under the name of a migration goes to production.
				Assert.DoesNotContain("name it", ex.Message);
			}
		}
	}

	[Fact]
	public async Task One_error_lists_all_wrong_names()
	{
		DbLiveProject project = CreateProject(source => source.AddFiles(
			"Migrations/007.migration.sql",
			"Migrations/007.setup.tests.sql",
			"Migrations/008.phones.tests.sql"
		));

		InvalidScriptNamesException ex = await Assert.ThrowsAsync<InvalidScriptNamesException>(project.GetMigrationTestsAsync);

		Assert.Equal(["Migrations/007.setup.tests.sql", "Migrations/008.phones.tests.sql"], ex.RelativePaths);
		Assert.Equal(
			string.Join(
				Environment.NewLine,
				"2 file(s) have a name that DbLive does not recognize. Rename them:",
				"- 'Migrations/007.setup.tests.sql': the data of the tests of a version is one file for all of them, '007.setup.test.sql'.",
				"- 'Migrations/008.phones.tests.sql': a test is '008.<name>.test.sql', without a dot in its name: '008.phones.test.sql'. "
				+ "If the file is not a test, name it '008.phones-tests.sql'."
			),
			ex.Message
		);
	}

	[Theory]
	[InlineData("007.tests.sql")]
	[InlineData("007.phones-test.sql")]
	[InlineData("007.test-phones.sql")]
	[InlineData("007.setup.sql")]
	[InlineData("007.migration.test-data.sql")]
	public async Task Name_without_the_type_of_a_test_is_a_migration(string fileName)
	{
		DbLiveProject project = CreateProject(source => source.AddFile($"Migrations/{fileName}"));

		_ = Assert.Single(await project.GetMigrationsAsync());
		Assert.Empty(await project.GetMigrationTestsAsync());
	}

	[Fact]
	public async Task Test_without_data_names_the_file_to_add()
	{
		DbLiveProject project = CreateProject(source => source.AddFiles(
			"Migrations/007.migration.sql",
			"Migrations/Tests/007.phones.test.sql"
		));

		MigrationTestFilesException ex = await Assert.ThrowsAsync<MigrationTestFilesException>(project.GetMigrationsAsync);

		Assert.Equal(["Migrations/Tests/007.phones.test.sql"], ex.RelativePaths);
		Assert.EndsWith(
			"- 'Migrations/Tests/007.phones.test.sql' has no data: add 'Migrations/Tests/007.setup.test.sql', the rows that are in the tables before migration 7 runs.",
			ex.Message
		);
	}

	[Fact]
	public async Task Data_without_a_test_names_the_file_to_add()
	{
		DbLiveProject project = CreateProject(source => source.AddFiles("Migrations/007.migration.sql", "Migrations/007.setup.test.sql"));

		MigrationTestFilesException ex = await Assert.ThrowsAsync<MigrationTestFilesException>(project.GetMigrationsAsync);

		Assert.Equal(["Migrations/007.setup.test.sql"], ex.RelativePaths);
		Assert.EndsWith(
			"- 'Migrations/007.setup.test.sql' is the data of a test that does not exist: add the test, 'Migrations/007.<name>.test.sql', or delete the file.",
			ex.Message
		);
	}

	[Fact]
	public async Task Every_version_with_a_wrong_pair_is_in_one_error()
	{
		DbLiveProject project = CreateProject(source => source.AddFiles(
			"Migrations/007.migration.sql",
			"Migrations/007.setup.test.sql",
			"Migrations/7.setup.test.sql",
			"Migrations/007.phones.test.sql",
			"Migrations/008.migration.sql",
			"Migrations/008.a.test.sql",
			"Migrations/008.c.test.sql"
		));

		MigrationTestFilesException ex = await Assert.ThrowsAsync<MigrationTestFilesException>(project.GetMigrationsAsync);

		Assert.Equal(
			["Migrations/007.setup.test.sql", "Migrations/7.setup.test.sql", "Migrations/008.a.test.sql", "Migrations/008.c.test.sql"],
			ex.RelativePaths
		);
		Assert.Contains("- 'Migrations/007.setup.test.sql', 'Migrations/7.setup.test.sql' are the data of the tests of version 7: keep one of them", ex.Message);
		Assert.Contains("- 'Migrations/008.a.test.sql', 'Migrations/008.c.test.sql' have no data: add 'Migrations/008.setup.test.sql'", ex.Message);
	}

	/// <summary>DbLive 2 read it as a breaking script with the name "test".</summary>
	[Fact]
	public async Task Breaking_script_named_as_a_test_gets_its_new_name()
	{
		DbLiveProject project = CreateProject(source => source.AddFiles("Migrations/002.m.sql", "Migrations/002.b.test.sql"));

		MigrationTestFilesException ex = await Assert.ThrowsAsync<MigrationTestFilesException>(project.GetMigrationsAsync);

		Assert.EndsWith("If 'Migrations/002.b.test.sql' is not a test, name it '002.breaking.sql'.", ex.Message);
	}

	[Theory]
	[InlineData("005.phones.test.sql", "005.phones-test.sql")]
	[InlineData("005.m.test.sql", "005.migration.sql")]
	public async Task Migration_named_as_a_test_gets_its_new_name(string fileName, string newName)
	{
		DbLiveProject project = CreateProject(source => source.AddFiles("Migrations/004.migration.sql", $"Migrations/{fileName}"));

		MigrationItemMustExistsException ex = await Assert.ThrowsAsync<MigrationItemMustExistsException>(project.GetMigrationsAsync);

		Assert.Equal([$"Migrations/{fileName}"], ex.RelativePaths);
		Assert.Contains($"'Migrations/{fileName}' is a test by its name: if it is the migration, name it '{newName}'.", ex.Message);
	}

	/// <summary>Test data under the name of a migration goes to production, so the message does not offer one.</summary>
	[Fact]
	public async Task Data_of_a_version_without_a_migration_gets_no_name_of_a_migration()
	{
		DbLiveProject project = CreateProject(source => source.AddFiles("Migrations/005.setup.test.sql"));

		MigrationItemMustExistsException ex = await Assert.ThrowsAsync<MigrationItemMustExistsException>(project.GetMigrationsAsync);

		Assert.Equal(["Migrations/005.setup.test.sql"], ex.RelativePaths);
		Assert.DoesNotContain("name it", ex.Message);
	}

	[Fact]
	public async Task Data_named_as_a_second_migration_gets_the_names_of_a_test()
	{
		DbLiveProject project = CreateProject(source => source.AddFiles(
			"Migrations/007.migration.sql",
			"Migrations/007.setup.sql",
			"Migrations/007.phones.test.sql"
		));

		DuplicateMigrationItemException ex = await Assert.ThrowsAsync<DuplicateMigrationItemException>(project.GetMigrationsAsync);

		Assert.EndsWith("A test of the migration is named '007.<name>.test.sql', the data of its tests '007.setup.test.sql'.", ex.Message);
	}

	[Theory]
	[InlineData("setup.test.sql")]
	[InlineData("phones-moved.test.sql")]
	[InlineData("v7.setup.tests.sql")]
	public async Task Test_without_a_version_is_an_invalid_version(string fileName)
	{
		DbLiveProject project = CreateProject(source => source.AddFiles("Migrations/007.migration.sql", $"Migrations/{fileName}"));

		InvalidMigrationVersionException ex = await Assert.ThrowsAsync<InvalidMigrationVersionException>(project.GetMigrationsAsync);

		Assert.Equal(fileName, ex.FileName);
	}

	[Theory]
	[InlineData("007.undo.test.sql")]
	[InlineData("007.u.setup.test.sql")]
	public async Task Undo_file_stays_an_undo_file(string fileName)
	{
		DbLiveProject project = CreateProject(source => source.AddFiles("Migrations/007.migration.sql", $"Migrations/{fileName}"));

		_ = await Assert.ThrowsAsync<UndoNotSupportedException>(project.GetMigrationsAsync);
	}

	/// <summary>The load of a deployment reads all of them; a test framework reads the tests only.</summary>
	[Fact]
	public async Task Every_read_of_the_project_checks_the_names()
	{
		DbLiveProject project = CreateProject(source => source.AddFiles("Code/a.sql", "Tests/a.sql", "Migrations/007.phones.tests.sql"));

		_ = await Assert.ThrowsAsync<InvalidScriptNamesException>(project.GetMigrationsAsync);
		_ = await Assert.ThrowsAsync<InvalidScriptNamesException>(project.GetMigrationTestsAsync);
		_ = await Assert.ThrowsAsync<InvalidScriptNamesException>(project.GetCodeGroupsAsync);
		_ = await Assert.ThrowsAsync<InvalidScriptNamesException>(project.GetCodeBreakingItemsAsync);
		_ = await Assert.ThrowsAsync<InvalidScriptNamesException>(project.GetTestsAsync);
		_ = await Assert.ThrowsAsync<InvalidScriptNamesException>(() => project.GetFolderItemsAsync(ProjectFolder.BeforeDeploy));
	}

	private static DbLiveProject CreateProject(Action<InMemoryScriptSource> addFiles)
	{
		MockSet mockSet = new();
		addFiles(mockSet.ScriptSource);
		return mockSet.CreateUsingMocks<DbLiveProject>();
	}
}
