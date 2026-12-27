namespace DbLive.Tests.Project;

public class SettingsTests
{
	[Fact]
	public async Task LoadSettings()
	{
		MockSet mockSet = new();

		mockSet.ScriptSource.AddFile("settings.json", """
			{
				"TransactionWrapLevel": "None"
			}
			""");

		SettingsAccessor settingsAccessor = mockSet.CreateUsingMocks<SettingsAccessor>();

		DbLiveSettings settings = await settingsAccessor.GetProjectSettingsAsync();

		Assert.NotNull(settings);
		Assert.Equal(TransactionWrapLevel.None, settings.TransactionWrapLevel);


		Assert.Equal(settings, await settingsAccessor.GetProjectSettingsAsync());
	}

	[Fact]
	public async Task DefaultSettings()
	{
		MockSet mockSet = new();

		// only the settings file in the root counts.
		mockSet.ScriptSource.AddFile("Code/settings.json", """{ "TransactionWrapLevel": "None" }""");

		SettingsAccessor settingsAccessor = mockSet.CreateUsingMocks<SettingsAccessor>();

		DbLiveSettings settings = await settingsAccessor.GetProjectSettingsAsync();

		Assert.NotNull(settings);
		Assert.Equal(TransactionWrapLevel.Migration, settings.TransactionWrapLevel);
	}

	[Fact]
	public async Task LoadSettings_WithProjectId()
	{
		MockSet mockSet = new();

		mockSet.ScriptSource.AddFile("Settings.JSON", """
			{
				"ProjectId": "my-operational-db"
			}
			""");

		SettingsAccessor settingsAccessor = mockSet.CreateUsingMocks<SettingsAccessor>();

		DbLiveSettings settings = await settingsAccessor.GetProjectSettingsAsync();

		Assert.Equal("my-operational-db", settings.ProjectId);
	}

	[Theory]
	[InlineData("")]
	[InlineData(" \r\n\t")]
	public async Task LoadSettings_EmptyFile_DefaultSettings(string json)
	{
		MockSet mockSet = new();

		mockSet.ScriptSource.AddFile("settings.json", json);

		SettingsAccessor settingsAccessor = mockSet.CreateUsingMocks<SettingsAccessor>();

		DbLiveSettings settings = await settingsAccessor.GetProjectSettingsAsync();

		Assert.Equal(TransactionWrapLevel.Migration, settings.TransactionWrapLevel);
	}

	[Theory]
	[InlineData("settings.json", """{ "MaxCodeDeployRetries": 5 }""", "'MaxCodeDeployRetries'")]
	// a property of DbLiveSettings, but only the tests set it: not a key of the file.
	[InlineData("settings.json", """{ "LogSelfDeploy": true }""", "'LogSelfDeploy'")]
	[InlineData("settings.json", """{ "transactionWrapLevel": "None" }""", "'transactionWrapLevel'")]
	[InlineData("settings.json", """{ "TransactionWrapLevel": "Nope" }""", "$.TransactionWrapLevel")]
	// a number, also in a string, is an error: only the name of a value (EnumSettingConverterTests).
	[InlineData("settings.json", """{ "TransactionWrapLevel": 3 }""", "The value of 'TransactionWrapLevel' must be \"Deployment\", \"Migration\" or \"None\".")]
	[InlineData("settings.json", """{ "TransactionIsolationLevel": "7" }""", "The value of 'TransactionIsolationLevel' must be ")]
	[InlineData("settings.json", """{ "TransactionWrapLevel": "None", }""", "trailing comma")]
	[InlineData("Settings.JSON", """{ "TransactionWrapLevel": """, "LineNumber")]
	// a short form of the .NET TimeSpan format (TimeSpanSettingConverterTests).
	[InlineData("settings.json", """{ "CodeItemTimeout": "02:00" }""", "'CodeItemTimeout'")]
	// System.Text.Json takes null for a string or a list, and for an item of a list: DbLive checks the values itself.
	[InlineData("settings.json", """{ "MigrationsFolder": null }""", "'MigrationsFolder'")]
	[InlineData("settings.json", """{ "CodeFolder": null }""", "'CodeFolder'")]
	[InlineData("settings.json", """{ "TestsFolder": null }""", "'TestsFolder'")]
	[InlineData("settings.json", """{ "BeforeDeployFolder": null }""", "'BeforeDeployFolder'")]
	[InlineData("settings.json", """{ "AfterDeployFolder": null }""", "'AfterDeployFolder'")]
	// removed in 3.0.0: the error says to rename the tests first, whatever the value is.
	[InlineData("settings.json", """{ "TestFilePatterns": [ "*_test.sql" ] }""", "First rename every file of the Code folder that matches its patterns to '<name>.test.sql', then delete the key")]
	[InlineData("settings.json", """{ "TestFilePatterns": null }""", "to '<name>.test.sql', then delete the key")]
	[InlineData("settings.json", """{ "MaxCodeDeployRetries": 5, "TestFilePatterns": [] /* no tests */ }""", "Path: $.TestFilePatterns.")]
	// not a key of the root object.
	[InlineData("settings.json", """[ "TestFilePatterns" ]""", "could not be converted")]
	[InlineData("settings.json", """{ "CodeSubFoldersDeploymentOrder": null }""", "'CodeSubFoldersDeploymentOrder'")]
	[InlineData("settings.json", """{ "CodeSubFoldersDeploymentOrder": [ null ] }""", "$.CodeSubFoldersDeploymentOrder[0]")]
	// null is an error for every key: no ID is a missing key.
	[InlineData("settings.json", """{ "ProjectId": null }""", "The value of 'ProjectId' cannot be null. Path: $.ProjectId.")]
	// an enum: the error of the converter of DbLive; a number and true/false: the error of System.Text.Json.
	[InlineData("settings.json", """{ "TransactionWrapLevel": null }""", "The value of 'TransactionWrapLevel' cannot be null. Path: $.TransactionWrapLevel.")]
	[InlineData("settings.json", "null", "The file cannot be null. Path: $.")]
	// an unknown key first: the error of System.Text.Json.
	[InlineData("settings.json", """{ "MaxCodeDeployRetries": null }""", "could not be mapped")]
	public async Task LoadSettings_InvalidFile_ErrorNamesFile(string fileName, string json, string expectedDetail)
	{
		MockSet mockSet = new();

		mockSet.ScriptSource.AddFile(fileName, json);

		SettingsAccessor settingsAccessor = mockSet.CreateUsingMocks<SettingsAccessor>();

		InvalidProjectSettingsException e = await Assert.ThrowsAsync<InvalidProjectSettingsException>(settingsAccessor.GetProjectSettingsAsync);

		Assert.Equal(fileName, e.RelativePath);
		Assert.StartsWith($"Invalid project settings file {fileName}: ", e.Message);
		Assert.Contains(expectedDetail, e.Message);
		Assert.IsAssignableFrom<System.Text.Json.JsonException>(e.InnerException);
	}

	[Fact]
	public async Task LoadSettings_ProjectIdOfMaxLength()
	{
		MockSet mockSet = new();

		string projectId = new('a', ProjectIdTools.MaxLength);
		mockSet.ScriptSource.AddFile("settings.json", $$"""{ "ProjectId": "{{projectId}}" }""");

		SettingsAccessor settingsAccessor = mockSet.CreateUsingMocks<SettingsAccessor>();

		DbLiveSettings settings = await settingsAccessor.GetProjectSettingsAsync();

		Assert.Equal(projectId, settings.ProjectId);
	}

	[Fact]
	public async Task LoadSettings_ProjectIdTooLong_ErrorNamesFile()
	{
		MockSet mockSet = new();

		// dblive.version.project_id is nvarchar(128) on SQL Server and varchar(128) on PostgreSQL.
		mockSet.ScriptSource.AddFile("settings.json", $$"""{ "ProjectId": "{{new string('a', ProjectIdTools.MaxLength + 1)}}" }""");

		SettingsAccessor settingsAccessor = mockSet.CreateUsingMocks<SettingsAccessor>();

		InvalidProjectSettingsException e = await Assert.ThrowsAsync<InvalidProjectSettingsException>(settingsAccessor.GetProjectSettingsAsync);

		Assert.Equal("settings.json", e.RelativePath);
		Assert.Equal(
			"Invalid project settings file settings.json: The value of 'ProjectId' cannot be longer than 128 characters. Path: $.ProjectId.",
			e.Message
		);
		Assert.IsAssignableFrom<System.Text.Json.JsonException>(e.InnerException);
	}

	[Fact]
	public async Task LoadSettings_FailedRead_ReadAgain()
	{
		MockSet mockSet = new();

		mockSet.ScriptSource
			.AddFile("settings.json", """{ "TransactionWrapLevel": "None" }""")
			.FailNextRead("settings.json", new IOException("The file is being used by another process."));

		SettingsAccessor settingsAccessor = mockSet.CreateUsingMocks<SettingsAccessor>();

		// a file locked for a moment: the first deployment fails.
		_ = await Assert.ThrowsAsync<IOException>(settingsAccessor.GetProjectSettingsAsync);

		// the next deployment from the same builder reads the file again.
		DbLiveSettings settings = await settingsAccessor.GetProjectSettingsAsync();
		Assert.Equal(TransactionWrapLevel.None, settings.TransactionWrapLevel);

		// a successful read is kept.
		Assert.Same(settings, await settingsAccessor.GetProjectSettingsAsync());
		Assert.Equal(2, mockSet.ScriptSource.ReadCount("settings.json"));
	}
}
