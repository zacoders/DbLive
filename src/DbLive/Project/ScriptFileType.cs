namespace DbLive.Project;

/// <summary>
/// What a file is by its folder and its name.
/// </summary>
internal enum ScriptFileType
{
	/// <summary><c>007.phones.sql</c>, <c>007.migration.sql</c>, <c>007.phones.migration.sql</c> of the Migrations folder.</summary>
	Migration,

	/// <summary><c>007.breaking.sql</c>, <c>007.phones.breaking.sql</c>; <c>breaking.sql</c>, <c>GetUser.breaking.sql</c> of the Code folder.</summary>
	Breaking,

	/// <summary><c>007.phones.settings.json</c>, the settings of <c>007.phones.sql</c>.</summary>
	MigrationSettings,

	/// <summary><c>007.breaking.settings.json</c>, the settings of <c>007.breaking.sql</c>.</summary>
	BreakingSettings,

	/// <summary><c>007.phones-moved.test.sql</c>, <c>GetUser.test.sql</c>, any other <c>.sql</c> file of the Tests folder.</summary>
	Test,

	/// <summary>The data of the tests: <c>007.setup.test.sql</c> for its version, <c>setup.test.sql</c> for its folder.</summary>
	TestSetup,

	/// <summary><c>GetUser.sql</c>, <c>dbo.GetUser.sql</c> of the Code folder.</summary>
	CodeObject,

	/// <summary>A script of the BeforeDeploy or AfterDeploy folder.</summary>
	FolderScript
}
