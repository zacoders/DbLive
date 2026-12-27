namespace DbLive.Project;

/// <summary>
/// The files of the Migrations folder by version, checked without their content (<see cref="Read"/>).
/// </summary>
internal sealed class MigrationFiles
{
	private MigrationFiles(
		IReadOnlyList<(long Version, IReadOnlyDictionary<MigrationItemType, ScriptFile> Items)> migrations,
		IReadOnlyList<(ScriptFile Test, ScriptFile Setup)> tests
	)
	{
		Migrations = migrations;
		Tests = tests;
	}

	/// <summary>
	/// The scripts and the settings files of each version, sorted by version. Each version has its migration script, and a script for
	/// each settings file.
	/// </summary>
	public IReadOnlyList<(long Version, IReadOnlyDictionary<MigrationItemType, ScriptFile> Items)> Migrations { get; }

	/// <summary>
	/// The tests, each with the data of its version, in the order of the files. Each version has its migration script.
	/// </summary>
	public IReadOnlyList<(ScriptFile Test, ScriptFile Setup)> Tests { get; }

	/// <param name="files">The files of the Migrations folder and its subfolders, all with valid names. The version binds the files of a
	/// migration, in any folder: <c>Old/7.phones.test.sql</c> is a test of <c>007.migration.sql</c>.</param>
	/// <exception cref="DuplicateMigrationItemException"/>
	/// <exception cref="MigrationItemMustExistsException"/>
	/// <exception cref="MigrationSettingsWithoutScriptException"/>
	/// <exception cref="MigrationTestFilesException"/>
	public static MigrationFiles Read(IReadOnlyList<ScriptFile> files)
	{
		ILookup<long, ScriptFile> testFilesByVersion = files.Where(IsTestFile).ToLookup(f => f.Version);

		List<(long Version, IReadOnlyDictionary<MigrationItemType, ScriptFile> Items)> migrations = [];

		foreach (IGrouping<long, ScriptFile> versionFiles in files.GroupBy(f => f.Version).OrderBy(g => g.Key))
		{
			migrations.Add((versionFiles.Key, GetItems(versionFiles.Key, [.. versionFiles])));
		}

		CheckTestFiles(testFilesByVersion);

		return new MigrationFiles(
			migrations,
			[
				.. files
					.Where(f => f.Type == ScriptFileType.Test)
					.Select(t => (t, testFilesByVersion[t.Version].Single(f => f.Type == ScriptFileType.TestSetup)))
			]
		);
	}

	private static bool IsTestFile(ScriptFile file) => file.Type is ScriptFileType.Test or ScriptFileType.TestSetup;

	/// <summary>
	/// The scripts and the settings files of a version, by type.
	/// </summary>
	private static Dictionary<MigrationItemType, ScriptFile> GetItems(long version, IReadOnlyList<ScriptFile> versionFiles)
	{
		Dictionary<MigrationItemType, ScriptFile> items = [];

		foreach (ScriptFile file in versionFiles.Where(f => !IsTestFile(f)))
		{
			MigrationItemType itemType = GetItemType(file.Type);

			if (!items.TryAdd(itemType, file))
			{
				throw new DuplicateMigrationItemException(version, itemType, items[itemType].RelativePath, file.RelativePath);
			}
		}

		if (!items.ContainsKey(MigrationItemType.Migration))
		{
			// a migration under a name of DbLive 2, which is a test or a breaking script now. Not for the data of the tests: renamed to
			// a migration, it goes to production.
			ScriptFile? possibleMigration =
				versionFiles.FirstOrDefault(f => f.Type == ScriptFileType.Test)
				?? versionFiles.FirstOrDefault(f => f.Type == ScriptFileType.Breaking && f.Name.Length > 0);

			throw new MigrationItemMustExistsException(
				version,
				[.. versionFiles.Select(f => f.RelativePath).Order(StringComparer.OrdinalIgnoreCase)],
				possibleMigration is null
					? null
					: (
						possibleMigration.RelativePath,
						possibleMigration.Type == ScriptFileType.Test ? "a test" : "a breaking script",
						MigrationFileNameParser.GetMigrationName(possibleMigration.RelativePath)
					)
			);
		}

		foreach (MigrationItemType settingsType in items.Keys.Where(MigrationItemTypeMapper.IsSettings))
		{
			MigrationItemType scriptType = MigrationItemTypeMapper.GetScriptType(settingsType);

			if (!items.ContainsKey(scriptType))
			{
				throw new MigrationSettingsWithoutScriptException(items[settingsType].RelativePath, version, scriptType);
			}
		}

		return items;
	}

	private static MigrationItemType GetItemType(ScriptFileType type) => type switch
	{
		ScriptFileType.Migration => MigrationItemType.Migration,
		ScriptFileType.Breaking => MigrationItemType.Breaking,
		ScriptFileType.MigrationSettings => MigrationItemType.MigrationSettings,
		ScriptFileType.BreakingSettings => MigrationItemType.BreakingSettings,
		_ => throw new ArgumentOutOfRangeException(nameof(type), type, "Not an item of a migration.")
	};

	/// <summary>
	/// A test and its data come in a pair. A test without data checks nothing that an empty database does not, and one of the two under
	/// a wrong name is not seen otherwise.
	/// </summary>
	private static void CheckTestFiles(ILookup<long, ScriptFile> testFilesByVersion)
	{
		List<(IReadOnlyList<string> RelativePaths, string Problem)> problems = [];

		foreach (IGrouping<long, ScriptFile> testFiles in testFilesByVersion.OrderBy(g => g.Key))
		{
			ScriptFile[] setups = [.. testFiles.Where(t => t.Type == ScriptFileType.TestSetup)];
			ScriptFile[] tests = [.. testFiles.Where(t => t.Type == ScriptFileType.Test)];

			if (setups.Length > 1)
			{
				problems.Add((
					[.. setups.Select(s => s.RelativePath)],
					$"{Quote(setups)} are the data of the tests of version {testFiles.Key}: keep one of them, with the rows of all."
				));
			}
			else if (setups.Length == 0)
			{
				problems.Add((
					[.. tests.Select(t => t.RelativePath)],
					$"{Quote(tests)} {(tests.Length > 1 ? "have" : "has")} no data: add '{WithName(tests[0], "setup.test.sql")}', the rows that are in the tables before migration {testFiles.Key} runs."
				));
			}
			else if (tests.Length == 0)
			{
				problems.Add((
					[setups[0].RelativePath],
					$"'{setups[0].RelativePath}' is the data of a test that does not exist: add the test, '{WithName(setups[0], "<name>.test.sql")}', or delete the file."
				));
			}
		}

		if (problems.Count > 0)
		{
			throw new MigrationTestFilesException(problems);
		}

		static string Quote(IEnumerable<ScriptFile> files) => string.Join(", ", files.Select(f => $"'{f.RelativePath}'"));
	}

	/// <summary>
	/// The path of another file of the same version, in the same folder.
	/// </summary>
	private static string WithName(ScriptFile file, string name)
	{
		string folder = file.RelativePath[..^Path.GetFileName(file.RelativePath).Length];
		return $"{folder}{MigrationFileNameParser.GetVersionPart(file.RelativePath)}.{name}";
	}
}
