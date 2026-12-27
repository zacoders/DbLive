namespace DbLive.Tests.Project;

public class CodeBreakingItemsTests
{
	[Fact]
	public async Task Breaking_scripts_of_the_Code_folder_are_found_by_their_names()
	{
		MockSet mockSet = new();

		mockSet.ScriptSource
			.AddFile("Code/dbo/GetUser.breaking.sql", "drop proc if exists dbo.GetUser_v1")
			.AddFiles(
				"Code/dbo/GetUser.sql",
				"Code/dbo/breaking.sql",
				"Code/sales/GetOrder.breaking.sql",
				"Code/sales/BREAKING.SQL",
				"Code/sales/Old.Breaking.Sql",
				// not breaking names
				"Code/sales/breaking-news.sql",
				"Code/sales/breaking.sql.txt",
				// breaking scripts of a migration, a test and an AfterDeploy script, not of the Code folder
				"Migrations/001.migration.sql",
				"Migrations/001.breaking.sql",
				"Tests/t.b.sql",
				"AfterDeploy/b.sql"
			);

		DbLiveProject project = mockSet.CreateUsingMocks<DbLiveProject>();

		IReadOnlyList<GenericItem> items = await project.GetCodeBreakingItemsAsync();

		// sorted by relative path, ordinal, ignoring case.
		Assert.Equal(
			[
				"Code/dbo/breaking.sql",
				"Code/dbo/GetUser.breaking.sql",
				"Code/sales/BREAKING.SQL",
				"Code/sales/GetOrder.breaking.sql",
				"Code/sales/Old.Breaking.Sql"
			],
			items.Select(i => i.FileData.RelativePath)
		);

		GenericItem item = items[1];
		Assert.Equal("GetUser.breaking.sql", item.Name);
		Assert.Equal("drop proc if exists dbo.GetUser_v1", item.FileData.Content);
	}

	[Fact]
	public async Task Breaking_scripts_are_not_code_items_and_not_tests()
	{
		MockSet mockSet = new();

		mockSet.ScriptSource.AddFiles(
			"Code/GetUser.sql",
			"Code/GetUser.test.sql",
			"Code/GetUser.breaking.sql",
			"Code/GetUser.name-column.breaking.sql",
			"Code/breaking.sql"
		);

		DbLiveProject project = mockSet.CreateUsingMocks<DbLiveProject>();

		CodeGroup group = Assert.Single(await project.GetCodeGroupsAsync());
		Assert.Equal(["Code/GetUser.sql"], group.CodeItems.Select(i => i.FileData.RelativePath));

		TestItem test = Assert.Single(await project.GetTestsAsync());
		Assert.Equal("Code/GetUser.test.sql", test.FileData.RelativePath);

		Assert.Equal(3, (await project.GetCodeBreakingItemsAsync()).Count);
	}

	[Fact]
	public async Task Breaking_script_without_a_code_file_is_valid()
	{
		MockSet mockSet = new();

		// a procedure retired together with its file.
		mockSet.ScriptSource.AddFiles("Code/dbo/GetUser.sql", "Code/dbo/GetOrder.breaking.sql");

		DbLiveProject project = mockSet.CreateUsingMocks<DbLiveProject>();

		GenericItem item = Assert.Single(await project.GetCodeBreakingItemsAsync());
		Assert.Equal("Code/dbo/GetOrder.breaking.sql", item.FileData.RelativePath);
	}

	[Fact]
	public async Task Breaking_scripts_are_found_in_the_code_folder_from_the_settings()
	{
		MockSet mockSet = new();

		mockSet.SettingsAccessor.GetProjectSettingsAsync().Returns(new DbLiveSettings
		{
			CodeFolder = @"db\Code"
		});

		mockSet.ScriptSource.AddFiles("db/Code/GetUser.sql", "db/Code/GetUser.breaking.sql");

		DbLiveProject project = mockSet.CreateUsingMocks<DbLiveProject>();

		GenericItem item = Assert.Single(await project.GetCodeBreakingItemsAsync());
		Assert.Equal("db/Code/GetUser.breaking.sql", item.FileData.RelativePath);
	}

	[Fact]
	public async Task No_breaking_scripts()
	{
		MockSet mockSet = new();

		mockSet.ScriptSource.AddFiles("Code/GetUser.sql", "Migrations/001.migration.sql", "Migrations/001.breaking.sql");

		DbLiveProject project = mockSet.CreateUsingMocks<DbLiveProject>();

		Assert.Empty(await project.GetCodeBreakingItemsAsync());
	}
}
