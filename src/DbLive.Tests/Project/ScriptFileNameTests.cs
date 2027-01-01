using System.Text.RegularExpressions;

namespace DbLive.Tests.Project;

/// <summary>
/// The names of the files of all project folders, read through the project: each name is what the format says, or an error with the
/// right name. Nothing is read as something else in silence.
/// </summary>
public partial class ScriptFileNameTests
{
	[Theory]
	[InlineData("Migrations/007.phones.sql", nameof(ScriptFileType.Migration), "phones")]
	[InlineData("Migrations/007.migration.sql", nameof(ScriptFileType.Migration), "")]
	[InlineData("Migrations/007.phones.migration.sql", nameof(ScriptFileType.Migration), "phones")]
	[InlineData("Migrations/007.Phones.MIGRATION.SQL", nameof(ScriptFileType.Migration), "Phones")]
	[InlineData("Migrations/007.breaking.sql", nameof(ScriptFileType.Breaking), "")]
	[InlineData("Migrations/007.phones.breaking.sql", nameof(ScriptFileType.Breaking), "phones")]
	[InlineData("Migrations/007.phones.Breaking.Sql", nameof(ScriptFileType.Breaking), "phones")]
	[InlineData("Migrations/007.phones-moved.test.sql", nameof(ScriptFileType.Test), "phones-moved")]
	[InlineData("Migrations/007.setup.test.sql", nameof(ScriptFileType.TestSetup), "setup")]
	// good names of a migration too: accepted.
	[InlineData("Migrations/007.setup.sql", nameof(ScriptFileType.Migration), "setup")]
	[InlineData("Migrations/007.tests.sql", nameof(ScriptFileType.Migration), "tests")]
	[InlineData("Migrations/007.settings.sql", nameof(ScriptFileType.Migration), "settings")]
	[InlineData("Migrations/007.drop-phone-breaking.sql", nameof(ScriptFileType.Migration), "drop-phone-breaking")]
	[InlineData("Migrations/007.undo-orders.sql", nameof(ScriptFileType.Migration), "undo-orders")]
	[InlineData("Code/GetUser.sql", nameof(ScriptFileType.CodeObject), "")]
	[InlineData("Code/dbo.GetUser.sql", nameof(ScriptFileType.CodeObject), "")]
	[InlineData("Code/b.GetUser.sql", nameof(ScriptFileType.CodeObject), "")]
	[InlineData("Code/GetUser-breaking.sql", nameof(ScriptFileType.CodeObject), "")]
	[InlineData("Code/get_user_test.sql", nameof(ScriptFileType.CodeObject), "")]
	[InlineData("Code/breaking-news.sql", nameof(ScriptFileType.CodeObject), "")]
	[InlineData("Code/GetUser.breaking.sql", nameof(ScriptFileType.Breaking), "")]
	[InlineData("Code/dbo/BREAKING.sql", nameof(ScriptFileType.Breaking), "")]
	[InlineData("Code/dbo.GetUser.test.sql", nameof(ScriptFileType.Test), "")]
	[InlineData("Code/AddOrder.rejects_zero_quantity.test.sql", nameof(ScriptFileType.Test), "")]
	[InlineData("Code/dbo/Setup.Test.sql", nameof(ScriptFileType.TestSetup), "")]
	[InlineData("Tests/user-name-is-required.sql", nameof(ScriptFileType.Test), "")]
	[InlineData("Tests/t.b.sql", nameof(ScriptFileType.Test), "")]
	[InlineData("Tests/test.sql", nameof(ScriptFileType.Test), "")]
	[InlineData("Tests/setup.test.sql", nameof(ScriptFileType.TestSetup), "")]
	[InlineData("BeforeDeploy/b.sql", nameof(ScriptFileType.FolderScript), "")]
	[InlineData("AfterDeploy/statuses.dbo.sql", nameof(ScriptFileType.FolderScript), "")]
	[InlineData("AfterDeploy/test.sql", nameof(ScriptFileType.FolderScript), "")]
	public void Valid_name(string relativePath, string expectedType, string expectedName)
	{
		// ScriptFileType is internal: a public test method takes the name of the value.
		ScriptFile file = Assert.Single(Parse(relativePath));

		Assert.Null(file.Problem);
		Assert.Null(file.NewFileName);
		Assert.Equal(expectedType, file.Type.ToString());
		Assert.Equal(expectedName, file.Name);
		Assert.Equal(relativePath, file.RelativePath);
	}

	// the right name of each file, and the name for its other meaning when the name alone cannot tell.
	[Theory]
	// the type first
	[InlineData("Migrations/007.b.drop-phone.sql", "007.drop-phone.breaking.sql", null)]
	[InlineData("Migrations/007.breaking.drop-phone.sql", "007.drop-phone.breaking.sql", null)]
	[InlineData("Migrations/007.B.Drop.Phone.sql", "007.Drop-Phone.breaking.sql", null)]
	[InlineData("Migrations/007.breaking.drop-phone.breaking.sql", "007.drop-phone.breaking.sql", null)]
	[InlineData("Migrations/007.m.orders.sql", "007.orders.sql", null)]
	[InlineData("Migrations/007.migration.orders.sql", "007.orders.sql", null)]
	[InlineData("Migrations/007.m.setup.sql", "007.setup.sql", null)]
	[InlineData("Migrations/007.migration.breaking.sql", "007.migration.sql", "007.breaking.sql")]
	[InlineData("Migrations/007.m.phones.breaking.sql", "007.phones.sql", "007.phones.breaking.sql")]
	[InlineData("Migrations/007.b.phones.migration.sql", "007.phones.breaking.sql", "007.phones.sql")]
	// a short form
	[InlineData("Migrations/007.m.sql", "007.migration.sql", null)]
	[InlineData("Migrations/007.b.sql", "007.breaking.sql", null)]
	[InlineData("Migrations/007.phones.m.sql", "007.phones.sql", null)]
	[InlineData("Migrations/008.drop-phone.b.sql", "008.drop-phone.breaking.sql", "008.drop-phone-b.sql")]
	// a dot in the name, an unknown type
	[InlineData("Migrations/005.dbo.Users.sql", "005.dbo-Users.sql", null)]
	[InlineData("Migrations/005.dbo.Users.migration.sql", "005.dbo-Users.sql", null)]
	[InlineData("Migrations/005.dbo.Users.breaking.sql", "005.dbo-Users.breaking.sql", "005.dbo-Users-breaking.sql")]
	[InlineData("Migrations/007.phones.braking.sql", "007.phones-braking.sql", null)]
	[InlineData("Migrations/007.phones.up.sql", "007.phones-up.sql", null)]
	[InlineData("Migrations/008.phones.down.sql", "008.phones-down.sql", null)]
	[InlineData("Migrations/007.sql", "007.migration.sql", null)]
	[InlineData("Migrations/007..sql", "007.migration.sql", null)]
	[InlineData("Migrations/007..phones.sql", "007.phones.sql", null)]
	[InlineData("Migrations/007.phones..breaking.sql", "007.phones.breaking.sql", null)]
	// a test or its data
	[InlineData("Migrations/005.test.sql", "005.migration.sql", null)]
	[InlineData("Migrations/005.t.sql", "005.migration.sql", null)]
	[InlineData("Migrations/007.phones.t.sql", "007.phones.test.sql", "007.phones-t.sql")]
	[InlineData("Migrations/007.phones.spec.sql", "007.phones.test.sql", "007.phones-spec.sql")]
	[InlineData("Migrations/007.t.phones.sql", "007.phones.test.sql", "007.t-phones.sql")]
	[InlineData("Migrations/007.test.phones.sql", "007.phones.test.sql", "007.test-phones.sql")]
	// a test word first and the type of a script last (1020): no name of a test, which the author would take for a breaking script.
	[InlineData("Migrations/007.test.phones.breaking.sql", "007.test-phones.breaking.sql", null)]
	[InlineData("Migrations/007.t.phones.b.sql", "007.t-phones.breaking.sql", null)]
	[InlineData("Migrations/007.test.phones.migration.sql", "007.test-phones.sql", null)]
	[InlineData("Migrations/007.test.setup.breaking.sql", "007.test-setup.breaking.sql", null)]
	[InlineData("Migrations/007.test.breaking.sql", "007.breaking.sql", "007.setup.test.sql")]
	[InlineData("Migrations/007.test.migration.sql", "007.migration.sql", "007.setup.test.sql")]
	[InlineData("Migrations/007.b.test.sql", "007.breaking.sql", null)]
	[InlineData("Migrations/007.migration.test.sql", "007.migration.sql", null)]
	[InlineData("Migrations/007.setup.tests.sql", "007.setup.test.sql", null)]
	[InlineData("Migrations/007.phones.setup.test.sql", "007.setup.test.sql", null)]
	[InlineData("Migrations/007.setup.t.sql", "007.setup.test.sql", null)]
	[InlineData("Migrations/007.phones.setup.sql", "007.phones-setup.sql", "007.setup.test.sql")]
	// the Code folder
	[InlineData("Code/GetUser.b.sql", "GetUser.breaking.sql", "GetUser-b.sql")]
	[InlineData("Code/dbo.GetUser.B.SQL", "dbo.GetUser.breaking.sql", "dbo.GetUser-B.sql")]
	[InlineData("Code/b.sql", "breaking.sql", null)]
	[InlineData("Code/breaking.GetUser.sql", "GetUser.breaking.sql", "breaking-GetUser.sql")]
	[InlineData("Code/breaking.breaking.sql", "breaking.sql", null)]
	[InlineData("Code/GetUser.t.sql", "GetUser.test.sql", "GetUser-t.sql")]
	[InlineData("Code/t.GetUser.sql", "GetUser.test.sql", "t-GetUser.sql")]
	[InlineData("Code/test.GetUser.sql", "GetUser.test.sql", "test-GetUser.sql")]
	[InlineData("Code/tests.GetUser.sql", "GetUser.test.sql", "tests-GetUser.sql")]
	[InlineData("Code/test.GetUser.test.sql", "GetUser.test.sql", "test-GetUser-test.sql")]
	[InlineData("Code/t.test.GetUser.sql", "GetUser.test.sql", "t-test.GetUser.sql")]
	[InlineData("Code/test.GetUser.breaking.sql", "test-GetUser.breaking.sql", null)]
	[InlineData("Code/GetUser.tests.sql", "GetUser.test.sql", "GetUser-tests.sql")]
	[InlineData("Code/GetUser.spec.sql", "GetUser.test.sql", "GetUser-spec.sql")]
	[InlineData("Code/dbo.t.sql", "dbo.test.sql", "dbo-t.sql")]
	[InlineData("Code/dbo.b.sql", "dbo.breaking.sql", "dbo-b.sql")]
	[InlineData("Code/setup.sql", "setup.test.sql", null)]
	[InlineData("Code/setup.tests.sql", "setup.test.sql", "setup-tests.sql")]
	[InlineData("Code/test.setup.sql", "setup.test.sql", "test-setup.sql")]
	[InlineData("Code/GetUser.setup.sql", "setup.test.sql", "GetUser-setup.sql")]
	// the other folders
	[InlineData("Tests/GetUser.breaking.sql", "GetUser-breaking.sql", null)]
	[InlineData("BeforeDeploy/drop-old.breaking.sql", "drop-old-breaking.sql", null)]
	[InlineData("AfterDeploy/drop-old.breaking.sql", "drop-old-breaking.sql", null)]
	[InlineData("AfterDeploy/statuses.test.sql", "statuses-test.sql", null)]
	[InlineData("BeforeDeploy/setup.test.sql", "setup-test.sql", null)]
	public async Task Wrong_name_is_an_error_with_the_right_one(string relativePath, string newFileName, string? otherName)
	{
		ScriptFile file = Assert.Single(Parse(relativePath));

		Assert.Equal(newFileName, file.NewFileName);
		Assert.Contains($"'{newFileName}'", file.Problem);
		if (otherName is not null)
		{
			Assert.Contains($"'{otherName}'", file.Problem);
		}

		await AssertInvalid(relativePath);
	}

	[Theory]
	[InlineData("Code/test.sql", "'<object>.test.sql'")]
	[InlineData("Code/tests.sql", "'<object>.test.sql'")]
	[InlineData("Code/t.sql", "'<object>.test.sql'")]
	[InlineData("Code/spec.sql", "'<object>.test.sql'")]
	[InlineData("Code/test.breaking.sql", "'<object>.breaking.sql'")]
	[InlineData("Code/t.b.sql", "'<object>.breaking.sql'")]
	[InlineData("Code/undo.sql", "delete the file")]
	[InlineData("Code/GetUser.undo.sql", "'GetUser-undo.sql'")]
	[InlineData("Code/migration.sql", "in the Migrations folder")]
	[InlineData("Code/005.migration.sql", "in the Migrations folder")]
	[InlineData("Code/GetUser.migration.sql", "'GetUser-migration.sql'")]
	[InlineData("Tests/breaking.sql", "in the Code folder")]
	[InlineData("AfterDeploy/Breaking.SQL", "in the Code folder")]
	// a settings file that DbLive never reads
	[InlineData("Code/GetUser.settings.json", "in the root of the scripts folder")]
	[InlineData("Code/settings.json", "in the root of the scripts folder")]
	[InlineData("Tests/Orders/a.settings.json", "in the root of the scripts folder")]
	[InlineData("BeforeDeploy/a.settings.json", "in the root of the scripts folder")]
	[InlineData("AfterDeploy/statuses.Settings.Json", "in the root of the scripts folder")]
	public async Task Wrong_name_without_a_right_one_says_what_to_do(string relativePath, string expected)
	{
		ScriptFile file = Assert.Single(Parse(relativePath));

		Assert.Null(file.NewFileName);
		Assert.Contains(expected, file.Problem);

		await AssertInvalid(relativePath);
	}

	/// <summary>
	/// The names that DbLive 2 read as something else without a message: a breaking script or test data as a migration, a test as code.
	/// Each is an error when it is the only file, and the file never is a migration or a code object.
	/// </summary>
	[Theory]
	[InlineData("Migrations/008.drop-phone.breaking.sql", typeof(MigrationItemMustExistsException))]
	[InlineData("Migrations/008.drop-phone.b.sql", typeof(InvalidScriptNamesException))]
	[InlineData("Migrations/008.drop-phone.braking.sql", typeof(InvalidScriptNamesException))]
	[InlineData("Migrations/008.phones.undo.sql", typeof(UndoNotSupportedException))]
	[InlineData("Migrations/008.phones.down.sql", typeof(InvalidScriptNamesException))]
	[InlineData("Migrations/008.setup.tests.sql", typeof(InvalidScriptNamesException))]
	[InlineData("Migrations/008.migration.setup.test.sql", typeof(InvalidScriptNamesException))]
	[InlineData("Migrations/008.breaking.phone-dropped.test.sql", typeof(InvalidScriptNamesException))]
	[InlineData("Migrations/008.breaking.setup.test.sql", typeof(InvalidScriptNamesException))]
	[InlineData("Code/breaking.GetUser.sql", typeof(InvalidScriptNamesException))]
	[InlineData("Code/GetUser.tests.sql", typeof(InvalidScriptNamesException))]
	[InlineData("Code/GetUser.spec.sql", typeof(InvalidScriptNamesException))]
	[InlineData("Code/setup.sql", typeof(InvalidScriptNamesException))]
	[InlineData("Code/setup.tests.sql", typeof(InvalidScriptNamesException))]
	[InlineData("Code/t.GetUser.sql", typeof(InvalidScriptNamesException))]
	[InlineData("Code/test.GetUser.sql", typeof(InvalidScriptNamesException))]
	[InlineData("Code/dbo.t.sql", typeof(InvalidScriptNamesException))]
	[InlineData("Code/dbo.b.sql", typeof(InvalidScriptNamesException))]
	[InlineData("Code/GetUser.settings.json", typeof(InvalidScriptNamesException))]
	[InlineData("AfterDeploy/statuses.settings.json", typeof(InvalidScriptNamesException))]
	[InlineData("AfterDeploy/drop-old.breaking.sql", typeof(InvalidScriptNamesException))]
	[InlineData("AfterDeploy/statuses.test.sql", typeof(InvalidScriptNamesException))]
	public async Task File_that_DbLive_2_read_as_something_else_is_an_error(string relativePath, Type exceptionType)
	{
		_ = await Assert.ThrowsAsync(exceptionType, CreateProject(relativePath).GetMigrationsAsync);

		// next to the migration of its version only the breaking script is valid, and it is one.
		DbLiveProject project = CreateProject("Migrations/008.migration.sql", relativePath);

		if (exceptionType == typeof(MigrationItemMustExistsException))
		{
			Migration migration = Assert.Single(await project.GetMigrationsAsync());
			Assert.Equal(relativePath, migration.Items[MigrationItemType.Breaking].FileData.RelativePath);
			return;
		}

		_ = await Assert.ThrowsAsync(exceptionType, project.GetMigrationsAsync);
	}

	/// <summary>
	/// Every name that a message suggests has to be valid itself, or an agent renames the file twice. All names of up to three parts of
	/// these words, in every folder.
	/// </summary>
	[Fact]
	public void Every_suggested_name_is_valid()
	{
		string[] words =
		[
			"m", "migration", "b", "breaking", "t", "test", "tests", "spec", "setup", "s", "settings", "undo", "u", "down", "Get", "dbo", ""
		];

		string[] names =
		[
			.. words,
			.. words.SelectMany(a => words.Select(b => $"{a}.{b}")),
			.. words.SelectMany(a => words.SelectMany(b => words.Select(c => $"{a}.{b}.{c}")))
		];

		int suggestions = 0;

		foreach (ScriptFolder folder in Enum.GetValues<ScriptFolder>())
		{
			foreach (string name in names)
			{
				string fileName = folder == ScriptFolder.Migrations ? $"007.{name}.sql" : $"{name}.sql";

				if (ParseFile(folder, fileName) is not { Problem: string problem })
				{
					continue;
				}

				foreach (string suggested in QuotedFileName().Matches(problem).Select(m => m.Groups[1].Value).Where(s => !s.Contains('<')))
				{
					// a test of the Code or Tests folder, suggested for a file of AfterDeploy.
					Assert.True(ParseFile(folder, suggested) is { Problem: null }, $"{folder}/{fileName}: '{suggested}' is not valid. {problem}");
					suggestions++;
				}
			}
		}

		Assert.True(suggestions > 5000, $"{suggestions} suggested names were checked");
	}

	/// <summary>The files of a project of DbLive 2 in every folder: one error, one round of renames, and the project loads.</summary>
	[Fact]
	public async Task One_error_lists_the_wrong_names_of_all_folders_and_its_renames_are_enough()
	{
		string[] files =
		[
			"settings.json",
			"Migrations/001.sql",
			"Migrations/002.m.users.sql",
			"Migrations/002.m.s.json",
			"Migrations/002.b.drop-name.sql",
			"Migrations/002.b.s.json",
			"Migrations/003.dbo.Orders.sql",
			"Migrations/003.migration.settings.json",
			"Migrations/004.migration.sql",
			"Migrations/004.migration.settings.json",
			"Migrations/Old/005.m.sql",
			"Migrations/005.b.sql",
			"Code/dbo.GetUser.sql",
			"Code/dbo.GetUser.b.sql",
			"Code/t.GetUser.sql",
			"Code/dbo/b.sql",
			"Code/dbo/setup.test.sql",
			"Code/dbo/GetOrder.t.sql",
			"Tests/t.sql",
			"AfterDeploy/statuses.test.sql"
		];

		InvalidScriptNamesException ex = await Assert.ThrowsAsync<InvalidScriptNamesException>(CreateProject(files).GetMigrationsAsync);

		Assert.Equal(
			[
				"Migrations/001.sql",
				"Migrations/002.b.drop-name.sql",
				"Migrations/002.b.s.json",
				"Migrations/002.m.s.json",
				"Migrations/002.m.users.sql",
				"Migrations/003.dbo.Orders.sql",
				"Migrations/003.migration.settings.json",
				"Migrations/005.b.sql",
				"Migrations/Old/005.m.sql",
				"Code/dbo.GetUser.b.sql",
				"Code/dbo/b.sql",
				"Code/dbo/GetOrder.t.sql",
				"Code/t.GetUser.sql",
				"AfterDeploy/statuses.test.sql"
			],
			ex.RelativePaths
		);

		Dictionary<string, string> newNames = Enum.GetValues<ScriptFolder>()
			.SelectMany(folder => ScriptFileNameParser.Parse(folder, [.. files.Where(f => f.StartsWith($"{folder}/", StringComparison.Ordinal))]))
			.Where(f => f.Problem is not null)
			.ToDictionary(f => f.RelativePath, f => f.NewFileName!);

		Assert.All(newNames, n => Assert.Contains($"- '{n.Key}': ", ex.Message));
		Assert.All(newNames, n => Assert.Contains($"'{n.Value}'", ex.Message));

		// a settings file takes the new name of its script.
		Assert.Equal("002.users.settings.json", newNames["Migrations/002.m.s.json"]);
		Assert.Equal("002.drop-name.breaking.settings.json", newNames["Migrations/002.b.s.json"]);
		Assert.Equal("003.dbo-Orders.settings.json", newNames["Migrations/003.migration.settings.json"]);

		DbLiveProject renamed = CreateProject([.. files.Select(f => newNames.TryGetValue(f, out string? name) ? $"{f[..^Path.GetFileName(f).Length]}{name}" : f)]);

		IReadOnlyList<Migration> migrations = await renamed.GetMigrationsAsync();
		Assert.Equal([1, 4, 2, 2, 2], migrations.Select(m => m.Items.Count));
		Assert.Equal(["Code/dbo.GetUser.sql"], (await renamed.GetCodeGroupsAsync()).SelectMany(g => g.CodeItems).Select(i => i.FileData.RelativePath));
		Assert.Equal(2, (await renamed.GetCodeBreakingItemsAsync()).Count);
		Assert.Equal(3, (await renamed.GetTestsAsync()).Count);
	}

	/// <summary>DbLive 2 took both files of each pair: a rename without a look at the other file loses a script.</summary>
	[Theory]
	[InlineData("Code/GetUser.b.sql", "Code/GetUser.breaking.sql", "'<object>.<part>.breaking.sql'")]
	[InlineData("Code/GetUser.t.sql", "Code/getuser.test.sql", "'<object>.<case>.test.sql'")]
	[InlineData("Code/GetUser.setup.sql", "Code/setup.test.sql", "join the files")]
	[InlineData("Migrations/007.b.sql", "Migrations/007.breaking.sql", "keep one of them")]
	[InlineData("AfterDeploy/a.test.sql", "AfterDeploy/a-test.sql", "give one of them another name")]
	public async Task Right_name_that_another_file_has_is_not_to_be_overwritten(string relativePath, string otherPath, string advice)
	{
		InvalidScriptNamesException ex = await Assert.ThrowsAsync<InvalidScriptNamesException>(
			CreateProject("Migrations/007.migration.sql", relativePath, otherPath).GetMigrationsAsync
		);

		Assert.Equal([relativePath], ex.RelativePaths);
		Assert.Contains($"Do not overwrite '{otherPath}', which has this name too: ", ex.Message);
		Assert.Contains(advice, ex.Message);
	}

	[Fact]
	public async Task Two_wrong_names_with_one_right_name()
	{
		InvalidScriptNamesException ex = await Assert.ThrowsAsync<InvalidScriptNamesException>(
			// in another folder the name is free.
			CreateProject("Code/GetUser.t.sql", "Code/test.GetUser.sql", "Code/Other/GetUser.t.sql").GetMigrationsAsync
		);

		string[] lines = ex.Message.Split(Environment.NewLine);
		Assert.Contains("Do not overwrite 'Code/test.GetUser.sql', which gets this name too: ", Assert.Single(lines, l => l.StartsWith("- 'Code/GetUser.t.sql'", StringComparison.Ordinal)));
		Assert.Contains("Do not overwrite 'Code/GetUser.t.sql', which gets this name too: ", Assert.Single(lines, l => l.StartsWith("- 'Code/test.GetUser.sql'", StringComparison.Ordinal)));
		Assert.DoesNotContain("overwrite", Assert.Single(lines, l => l.StartsWith("- 'Code/Other/GetUser.t.sql'", StringComparison.Ordinal)));
	}

	/// <summary>The settings of a tool, not of a script.</summary>
	[Fact]
	public async Task Hidden_settings_file_is_not_an_error()
	{
		DbLiveProject project = CreateProject("settings.json", "Code/.vscode/settings.json", "Code/GetUser.sql", "Code/config.json", "Tests/readme.md");

		_ = Assert.Single(await project.GetCodeGroupsAsync());
	}

	/// <summary>With CodeFolder "" the settings of the project are in the Code folder.</summary>
	[Fact]
	public async Task Settings_file_of_the_project_in_a_project_folder_that_is_the_root()
	{
		MockSet mockSet = new();
		mockSet.SettingsAccessor.GetProjectSettingsAsync().Returns(new DbLiveSettings { CodeFolder = "" });
		mockSet.ScriptSource.AddFiles("Settings.json", "GetUser.sql");

		_ = Assert.Single(await mockSet.CreateUsingMocks<DbLiveProject>().GetCodeGroupsAsync());
	}

	/// <summary>Every read of the project fails: a deployment reads the migrations first, a test framework only the tests.</summary>
	private static async Task AssertInvalid(string relativePath)
	{
		// next to a migration of the same version too: the error does not depend on the other files.
		foreach (string[] otherFiles in new string[][] { [], ["Migrations/007.other.sql", "Migrations/008.other.sql"] })
		{
			DbLiveProject project = CreateProject([relativePath, .. otherFiles]);

			InvalidScriptNamesException ex = await Assert.ThrowsAsync<InvalidScriptNamesException>(project.GetMigrationsAsync);
			Assert.Equal([relativePath], ex.RelativePaths);
			Assert.StartsWith($"1 file(s) have a name that DbLive does not recognize. Rename them:{Environment.NewLine}- '{relativePath}': ", ex.Message);

			_ = await Assert.ThrowsAsync<InvalidScriptNamesException>(project.GetMigrationTestsAsync);
			_ = await Assert.ThrowsAsync<InvalidScriptNamesException>(project.GetCodeGroupsAsync);
			_ = await Assert.ThrowsAsync<InvalidScriptNamesException>(project.GetCodeBreakingItemsAsync);
			_ = await Assert.ThrowsAsync<InvalidScriptNamesException>(project.GetTestsAsync);
			_ = await Assert.ThrowsAsync<InvalidScriptNamesException>(() => project.GetFolderItemsAsync(ProjectFolder.AfterDeploy));
		}
	}

	private static IReadOnlyList<ScriptFile> Parse(string relativePath) =>
		ScriptFileNameParser.Parse(Enum.Parse<ScriptFolder>(relativePath.Split('/')[0]), [relativePath]);

	private static ScriptFile? ParseFile(ScriptFolder folder, string fileName)
	{
		try
		{
			return ScriptFileNameParser.Parse(folder, [$"{folder}/{fileName}"]).SingleOrDefault();
		}
		catch (UndoNotSupportedException)
		{
			return null;
		}
	}

	private static DbLiveProject CreateProject(params string[] files)
	{
		MockSet mockSet = new();
		mockSet.ScriptSource.AddFiles(files);
		return mockSet.CreateUsingMocks<DbLiveProject>();
	}

	[GeneratedRegex(@"'([^' ]+\.(?:sql|json))'")]
	private static partial Regex QuotedFileName();
}
