namespace DbLive.Project;

/// <summary>
/// The files of the Migrations folder, read and checked by their names alone (<see cref="Read"/>), without their content.
/// </summary>
internal sealed class MigrationFiles
{
	private MigrationFiles(
		IReadOnlyList<(long Version, IReadOnlyList<MigrationItemInfo> Items)> migrations,
		IReadOnlyList<(MigrationTestFileInfo Test, MigrationTestFileInfo Setup)> tests
	)
	{
		Migrations = migrations;
		Tests = tests;
	}

	/// <summary>
	/// The scripts and the settings files of each version, sorted by version. Each version has its migration script, and a script for
	/// each settings file.
	/// </summary>
	public IReadOnlyList<(long Version, IReadOnlyList<MigrationItemInfo> Items)> Migrations { get; }

	/// <summary>
	/// The tests, each with the data of its version, in the order of the files. Each version has its migration script.
	/// </summary>
	public IReadOnlyList<(MigrationTestFileInfo Test, MigrationTestFileInfo Setup)> Tests { get; }

	/// <param name="relativePaths">The <c>.sql</c> and <c>.json</c> files of the Migrations folder and its subfolders, sorted by path.
	/// The version binds the files of a migration, in any folder: <c>Old/7.phones.test.sql</c> is a test of <c>007.migration.sql</c>.</param>
	/// <param name="validateVersion">One more check of the version of each file, or null.</param>
	/// <exception cref="InvalidMigrationVersionException"/>
	/// <exception cref="UndoNotSupportedException"/>
	/// <exception cref="ObsoleteMigrationSettingsFileException"/>
	/// <exception cref="UnknownMigrationSettingsException"/>
	/// <exception cref="InvalidScriptNamesException"/>
	/// <exception cref="DuplicateMigrationItemException"/>
	/// <exception cref="MigrationItemMustExistsException"/>
	/// <exception cref="MigrationSettingsWithoutScriptException"/>
	/// <exception cref="MigrationTestFilesException"/>
	public static MigrationFiles Read(IReadOnlyList<string> relativePaths, Action<string>? validateVersion)
	{
		List<MigrationItemInfo> items = [];
		List<MigrationTestFileInfo> testFiles = [];
		List<InvalidScriptName> invalidNames = [];

		foreach (string relativePath in relativePaths)
		{
			MigrationFileNameParser.ThrowIfUndo(relativePath);

			// before the name: "setup.test.sql" lacks its version, not its name.
			_ = MigrationFileNameParser.GetVersion(relativePath);

			if (MigrationTestFileNameParser.FindInvalidName(relativePath) is InvalidScriptName invalidName)
			{
				invalidNames.Add(invalidName);
				continue;
			}

			if (MigrationTestFileNameParser.GetTestFileInfo(relativePath) is MigrationTestFileInfo testFile)
			{
				testFiles.Add(testFile);
			}
			else
			{
				items.Add(MigrationFileNameParser.GetMigrationInfo(relativePath));
			}

			validateVersion?.Invoke(relativePath);
		}

		// before the checks of the versions: a version may lack its file only because the name of the file is wrong.
		if (invalidNames.Count > 0)
		{
			throw new InvalidScriptNamesException(invalidNames);
		}

		ILookup<long, MigrationItemInfo> itemsByVersion = items.ToLookup(i => i.Version);
		ILookup<long, MigrationTestFileInfo> testFilesByVersion = testFiles.ToLookup(t => t.Version);

		List<(long Version, IReadOnlyList<MigrationItemInfo> Items)> migrations = [];

		foreach (long version in itemsByVersion.Select(g => g.Key).Union(testFilesByVersion.Select(g => g.Key)).Order())
		{
			MigrationItemInfo[] versionItems = [.. itemsByVersion[version]];
			CheckItems(version, versionItems, [.. testFilesByVersion[version]]);
			migrations.Add((version, versionItems));
		}

		CheckTestFiles(testFilesByVersion);

		return new MigrationFiles(
			migrations,
			[.. testFiles.Where(t => !t.IsSetup).Select(t => (t, testFilesByVersion[t.Version].Single(f => f.IsSetup)))]
		);
	}

	private static void CheckItems(long version, IReadOnlyList<MigrationItemInfo> items, IReadOnlyList<MigrationTestFileInfo> testFiles)
	{
		Dictionary<MigrationItemType, MigrationItemInfo> itemsByType = [];

		foreach (MigrationItemInfo item in items)
		{
			if (!itemsByType.TryAdd(item.MigrationItemType, item))
			{
				throw new DuplicateMigrationItemException(
					version,
					item.MigrationItemType,
					itemsByType[item.MigrationItemType].RelativePath,
					item.RelativePath
				);
			}
		}

		if (!itemsByType.ContainsKey(MigrationItemType.Migration))
		{
			MigrationTestFileInfo? test = testFiles.FirstOrDefault(t => !t.IsSetup && !MigrationTestFileNameParser.IsNamedAsBreaking(t));

			throw new MigrationItemMustExistsException(
				version,
				[.. items.Select(i => i.RelativePath).Concat(testFiles.Select(t => t.RelativePath)).Order(StringComparer.OrdinalIgnoreCase)],
				// only for a test: the data of the tests, renamed to a migration, goes to production.
				test is null ? null : (test.RelativePath, MigrationTestFileNameParser.GetScriptName(test))
			);
		}

		foreach (MigrationItemInfo settingsItem in items.Where(i => MigrationItemTypeMapper.IsSettings(i.MigrationItemType)))
		{
			MigrationItemType scriptType = MigrationItemTypeMapper.GetScriptType(settingsItem.MigrationItemType);

			if (!itemsByType.ContainsKey(scriptType))
			{
				throw new MigrationSettingsWithoutScriptException(settingsItem.RelativePath, version, scriptType);
			}
		}
	}

	/// <summary>
	/// A test and its data come in a pair. A test without data checks nothing that an empty database does not, and one of the two under
	/// a wrong name is not seen otherwise.
	/// </summary>
	private static void CheckTestFiles(ILookup<long, MigrationTestFileInfo> testFilesByVersion)
	{
		List<(IReadOnlyList<string> RelativePaths, string Problem)> problems = [];

		foreach (IGrouping<long, MigrationTestFileInfo> testFiles in testFilesByVersion.OrderBy(g => g.Key))
		{
			MigrationTestFileInfo[] setups = [.. testFiles.Where(t => t.IsSetup)];
			MigrationTestFileInfo[] tests = [.. testFiles.Where(t => !t.IsSetup)];

			if (setups.Length > 1)
			{
				problems.Add((
					[.. setups.Select(s => s.RelativePath)],
					$"{Quote(setups)} are the data of the tests of version {testFiles.Key}: keep one of them, with the rows of all."
				));
			}
			else if (setups.Length == 0)
			{
				MigrationTestFileInfo? script = tests.FirstOrDefault(MigrationTestFileNameParser.IsNamedAsScript);

				problems.Add((
					[.. tests.Select(t => t.RelativePath)],
					$"{Quote(tests)} {(tests.Length > 1 ? "have" : "has")} no data: add '{WithName(tests[0], "setup.test.sql")}', the rows that are in the tables before migration {testFiles.Key} runs."
					+ (script is null
						? ""
						: $" If '{script.RelativePath}' is not a test, name it '{MigrationTestFileNameParser.GetScriptName(script)}'.")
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

		static string Quote(IEnumerable<MigrationTestFileInfo> files) => string.Join(", ", files.Select(f => $"'{f.RelativePath}'"));
	}

	/// <summary>
	/// The path of another file of the same version, in the same folder.
	/// </summary>
	private static string WithName(MigrationTestFileInfo file, string name)
	{
		string folder = file.RelativePath[..^Path.GetFileName(file.RelativePath).Length];
		return $"{folder}{MigrationFileNameParser.GetVersionPart(file.RelativePath)}.{name}";
	}
}
