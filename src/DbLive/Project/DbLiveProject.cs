namespace DbLive.Project;

internal class DbLiveProject(
	IScriptSource scriptSource,
	ISettingsAccessor settingsAccessor,
	IMigrationVersionValidator migrationVersionValidator,
	ILogger logger
) : IDbLiveProject
{
	/// <summary>
	/// How many files <see cref="FilesOutsideProjectFoldersException"/> and <see cref="FilesInSeveralProjectFoldersException"/> name.
	/// </summary>
	internal const int NamedFiles = 5;

	private readonly ILogger _logger = logger.ForContext(typeof(DbLiveProject));

	// a builder deploys one build: the project is read once per builder, like settings.json. Its deployments (an xUnit fixture deploys
	// more than once) and its tester ask for the same migrations and code; the files are listed and checked once, and each file is
	// read and hashed once.
	// A failed listing or read is not kept: the next call tries again.
	private readonly object _filesLock = new();
	private ProjectFiles? _files;
	private readonly ConcurrentDictionary<string, Task<FileData>> _fileData = new(StringComparer.Ordinal);

	public async Task<IReadOnlyList<CodeGroup>> GetCodeGroupsAsync()
	{
		DbLiveSettings projectSettings = await settingsAccessor.GetProjectSettingsAsync().ConfigureAwait(false);

		string codeFolder = ToFolder(projectSettings.CodeFolder);

		List<string> codeFiles = GetProjectFiles(projectSettings).GetPaths(ScriptFolder.Code, ScriptFileType.CodeObject);

		if (codeFiles.Count == 0)
		{
			// no groups, but each entry still matches no code files.
			foreach (string subFolder in projectSettings.CodeSubFoldersDeploymentOrder)
			{
				WarnSubFolderWithoutFiles(subFolder);
			}

			return [];
		}

		var result = new List<CodeGroup>();

		foreach (string subFolder in projectSettings.CodeSubFoldersDeploymentOrder)
		{
			string subFolderPath = Combine(codeFolder, ToFolder(subFolder));

			List<string> files = codeFiles.RemoveWhere(f => IsInFolder(f, subFolderPath));

			if (files.Count == 0)
			{
				WarnSubFolderWithoutFiles(subFolder);
			}

			result.Add(new CodeGroup
			{
				Path = subFolderPath,
				CodeItems = await GetCodeGroupItemsAsync(files).ConfigureAwait(false)
			});
		}

		// everything else as a separate group
		result.Add(new CodeGroup
		{
			Path = codeFolder,
			CodeItems = await GetCodeGroupItemsAsync(codeFiles).ConfigureAwait(false)
		});

		return result;
	}

	private void WarnSubFolderWithoutFiles(string subFolder) =>
		_logger.Warning("Code subfolder '{SubFolder}' from CodeSubFoldersDeploymentOrder matches no code files.", subFolder);

	private async Task<List<CodeItem>> GetCodeGroupItemsAsync(List<string> codeFiles)
	{
		List<CodeItem> codeItems = [];

		foreach (string relativePath in codeFiles)
		{
			var codeItem = new CodeItem
			{
				Name = Path.GetFileName(relativePath),
				FileData = await ReadFileDataAsync(relativePath).ConfigureAwait(false)
			};
			codeItems.Add(codeItem);
		}

		return codeItems;
	}

	/// <inheritdoc/>
	public async Task<IReadOnlyList<GenericItem>> GetCodeBreakingItemsAsync()
	{
		DbLiveSettings projectSettings = await settingsAccessor.GetProjectSettingsAsync().ConfigureAwait(false);

		List<GenericItem> items = [];

		foreach (string relativePath in GetProjectFiles(projectSettings).GetPaths(ScriptFolder.Code, ScriptFileType.Breaking))
		{
			var item = new GenericItem
			{
				Name = Path.GetFileName(relativePath),
				FileData = await ReadFileDataAsync(relativePath).ConfigureAwait(false)
			};
			items.Add(item);
		}

		return items.AsReadOnly();
	}

	public async Task<IReadOnlyList<Migration>> GetMigrationsAsync()
	{
		DbLiveSettings projectSettings = await settingsAccessor.GetProjectSettingsAsync().ConfigureAwait(false);

		// the versions are sorted, and their files were checked by name. A project without migrations (code only) is valid.
		List<Migration> migrations = [];
		foreach ((long migrationVersion, IReadOnlyDictionary<MigrationItemType, ScriptFile> versionItems) in GetProjectFiles(projectSettings).MigrationFiles.Migrations)
		{
			Dictionary<MigrationItemType, MigrationItem> items = [];
			foreach ((MigrationItemType itemType, ScriptFile file) in versionItems)
			{
				MigrationItem migrationItem = new()
				{
					MigrationItemType = itemType,
					Name = file.Name,
					FileData = await ReadFileDataAsync(file.RelativePath).ConfigureAwait(false)
				};
				items.Add(itemType, migrationItem);
			}

			foreach (MigrationItem settingsItem in items.Values.Where(i => MigrationItemTypeMapper.IsSettings(i.MigrationItemType)))
			{
				// parsing here, so an invalid settings file stops the deployment before anything is deployed.
				_ = SettingsTools.GetMigrationItemSettings(settingsItem.FileData.Content, settingsItem.FileData.RelativePath);
			}

			Migration migration = new()
			{
				Version = migrationVersion,
				Items = items
			};
			migrations.Add(migration);
		}

		return migrations.AsReadOnly();
	}

	/// <inheritdoc/>
	public async Task<IReadOnlyList<MigrationTestItem>> GetMigrationTestsAsync()
	{
		DbLiveSettings projectSettings = await settingsAccessor.GetProjectSettingsAsync().ConfigureAwait(false);

		List<MigrationTestItem> tests = [];

		foreach ((ScriptFile test, ScriptFile setup) in GetProjectFiles(projectSettings).MigrationFiles.Tests)
		{
			tests.Add(new MigrationTestItem
			{
				Version = test.Version,
				Name = Path.GetFileName(test.RelativePath),
				FileData = await ReadFileDataAsync(test.RelativePath).ConfigureAwait(false),
				SetupFileData = await ReadFileDataAsync(setup.RelativePath).ConfigureAwait(false)
			});
		}

		return tests.AsReadOnly();
	}

	public async Task<IReadOnlyCollection<TestItem>> GetTestsAsync()
	{
		DbLiveSettings projectSettings = await settingsAccessor.GetProjectSettingsAsync().ConfigureAwait(false);

		ProjectFiles files = GetProjectFiles(projectSettings);

		List<string> testFiles =
		[
			.. files.GetPaths(ScriptFolder.Tests, ScriptFileType.Test),
			.. files.GetPaths(ScriptFolder.Code, ScriptFileType.Test)
		];

		// a folder has one: two names that differ only by case fail the load.
		ILookup<string, string> setupPaths = files
			.GetPaths(ScriptFolder.Tests, ScriptFileType.TestSetup)
			.Concat(files.GetPaths(ScriptFolder.Code, ScriptFileType.TestSetup))
			.ToLookup(GetFolder, StringComparer.OrdinalIgnoreCase);

		List<TestItem> tests = [];

		foreach (string relativePath in testFiles)
		{
			string? setupPath = setupPaths[GetFolder(relativePath)].FirstOrDefault();

			TestItem testItem = new()
			{
				Name = Path.GetFileName(relativePath),
				FileData = await ReadFileDataAsync(relativePath).ConfigureAwait(false),
				SetupFileData = setupPath is null ? null : await ReadFileDataAsync(setupPath).ConfigureAwait(false)
			};

			tests.Add(testItem);
		}

		return tests.AsReadOnly();
	}

	/// <inheritdoc/>
	public async Task<ReadOnlyCollection<GenericItem>> GetFolderItemsAsync(ProjectFolder projectFolder)
	{
		DbLiveSettings projectSettings = await settingsAccessor.GetProjectSettingsAsync().ConfigureAwait(false);

		ScriptFolder folder = projectFolder switch
		{
			ProjectFolder.BeforeDeploy => ScriptFolder.BeforeDeploy,
			ProjectFolder.AfterDeploy => ScriptFolder.AfterDeploy,
			_ => throw new ArgumentOutOfRangeException(nameof(projectFolder), projectFolder, "Unknown ProjectFolder.")
		};

		List<GenericItem> items = [];

		foreach (string relativePath in GetProjectFiles(projectSettings).GetPaths(folder, ScriptFileType.FolderScript))
		{
			var item = new GenericItem
			{
				Name = Path.GetFileName(relativePath),
				FileData = await ReadFileDataAsync(relativePath).ConfigureAwait(false)
			};
			items.Add(item);
		}

		return items.AsReadOnly();
	}

	private async Task<FileData> ReadFileDataAsync(string relativePath)
	{
		Task<FileData> read = _fileData.GetOrAdd(relativePath, path => scriptSource.ReadFileDataAsync(path));

		try
		{
			return await read.ConfigureAwait(false);
		}
		catch
		{
			// a failed read is not kept, so the next deployment from this builder reads the file again (a file locked for
			// a moment by an antivirus). Only this read is removed: a later successful one may already be in the cache.
			_ = _fileData.TryRemove(new KeyValuePair<string, Task<FileData>>(relativePath, read));
			throw;
		}
	}

	private ProjectFiles GetProjectFiles(DbLiveSettings projectSettings)
	{
		lock (_filesLock)
		{
			return _files ??= ReadFiles(projectSettings);
		}
	}

	/// <param name="Files">The files of all project folders, each folder sorted by relative path the same way on every OS and in every culture.</param>
	/// <param name="MigrationFiles">Those of the Migrations folder, by version.</param>
	private sealed record ProjectFiles(IReadOnlyList<ScriptFile> Files, MigrationFiles MigrationFiles)
	{
		public List<string> GetPaths(ScriptFolder folder, ScriptFileType type) =>
			[.. Files.Where(f => f.Folder == folder && f.Type == type).Select(f => f.RelativePath)];
	}

	/// <summary>
	/// All files of the project. Every read checks all of them, whatever folder the files are in, so a deployment stops at the load
	/// of the project (<see cref="ProjectLoader"/>), before anything touches the server. The files pass the checks once; files that
	/// fail them are checked again on the next read, and fail again.
	/// </summary>
	/// <exception cref="ScriptPathsDifferOnlyByCaseException">
	/// Two paths differ only by case (possible on Linux): DbLive finds files and identifies them in the database
	/// ignoring case, so they would be one item.
	/// </exception>
	/// <exception cref="FilesOutsideProjectFoldersException">
	/// A file is outside the project folders and is not the root settings.json, so DbLive would never read it.
	/// </exception>
	/// <exception cref="FilesInSeveralProjectFoldersException">
	/// A file is in more than one project folder (CodeFolder "" or a project folder inside another one), so DbLive would read it
	/// more than once.
	/// </exception>
	/// <exception cref="InvalidScriptNamesException">
	/// Files have names that DbLive does not recognize, in any project folder: <see cref="ScriptFileNameParser"/>.
	/// </exception>
	/// <remarks>The files of the Migrations folder have more errors: <see cref="ScriptFileNameParser.Parse"/>, <see cref="MigrationFiles.Read"/>.</remarks>
	private ProjectFiles ReadFiles(DbLiveSettings projectSettings)
	{
		IReadOnlyList<string> files = scriptSource.GetFiles();

		// a pair fails when either comparison finds it equal: DbLive finds files with OrdinalIgnoreCase and identifies them in the
		// database by the stored path. They differ for a few letters: the Kelvin sign and k, or ẞ and ß, are one stored path but
		// different for OrdinalIgnoreCase; σ and ς are equal for OrdinalIgnoreCase, and for a case-insensitive collation of SQL Server.
		HashSet<string> paths = new(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, string> storedPaths = new(StringComparer.Ordinal);

		foreach (string file in files)
		{
			if (!paths.Add(file))
			{
				_ = paths.TryGetValue(file, out string? otherFile);
				throw new ScriptPathsDifferOnlyByCaseException(otherFile!, file);
			}

			string storedPath = file.ToStoredPath();
			if (!storedPaths.TryAdd(storedPath, file))
			{
				throw new ScriptPathsDifferOnlyByCaseException(storedPaths[storedPath], file);
			}
		}

		IReadOnlyList<(ScriptFolder Type, string Setting, string Folder)> projectFolders = GetProjectFolders(projectSettings);

		List<string> outsideFiles = [.. files.Where(f => IsOutsideProjectFolders(f, projectFolders)).Order(StringComparer.OrdinalIgnoreCase)];

		if (outsideFiles.Count > 0)
		{
			throw new FilesOutsideProjectFoldersException(
				outsideFiles.Count,
				[.. outsideFiles.Take(NamedFiles)],
				[.. projectFolders.Select(f => f.Folder)]
			);
		}

		// a check of the files, not of the settings: CodeFolder "" holds the other project folders, which is fine while they have no files.
		List<string> filesInSeveralFolders =
		[
			.. files
				.Where(f => !IsHidden(f) && GetProjectFoldersOf(f, projectFolders).Count > 1)
				.Order(StringComparer.OrdinalIgnoreCase)
		];

		if (filesInSeveralFolders.Count > 0)
		{
			throw new FilesInSeveralProjectFoldersException(
				filesInSeveralFolders.Count,
				[.. filesInSeveralFolders.Take(NamedFiles).Select(f => (f, GetProjectFoldersOf(f, projectFolders)))]
			);
		}

		List<ScriptFile> scriptFiles =
		[
			.. projectFolders.SelectMany(folder => ScriptFileNameParser.Parse(
				folder.Type,
				[
					.. files
						.Where(f => IsInFolder(f, folder.Folder) && !IsRootSettingsFile(f) && !IsHiddenSettingsFile(f, folder.Type))
						.Order(StringComparer.OrdinalIgnoreCase)
				]
			))
		];

		// before the checks of the versions: a version may lack its file only because the name of the file is wrong.
		if (scriptFiles.Any(f => f.Problem is not null))
		{
			throw new InvalidScriptNamesException(
				ScriptFileNameParser.GetProblems(scriptFiles),
				hasMigrations: scriptFiles.Any(f => f.Problem is not null && f.Folder == ScriptFolder.Migrations)
			);
		}

		ScriptFile[] migrationFiles = [.. scriptFiles.Where(f => f.Folder == ScriptFolder.Migrations)];

		if (projectSettings.EnforceTimestampVersion)
		{
			foreach (ScriptFile file in migrationFiles)
			{
				migrationVersionValidator.Validate(file.RelativePath);
			}
		}

		return new ProjectFiles(scriptFiles, MigrationFiles.Read(migrationFiles));
	}

	/// <summary>
	/// The folders DbLive reads scripts from, as relative paths, with the names of their settings.
	/// </summary>
	private static IReadOnlyList<(ScriptFolder Type, string Setting, string Folder)> GetProjectFolders(DbLiveSettings projectSettings) =>
	[
		(ScriptFolder.Migrations, nameof(DbLiveSettings.MigrationsFolder), ToFolder(projectSettings.MigrationsFolder)),
		(ScriptFolder.Code, nameof(DbLiveSettings.CodeFolder), ToFolder(projectSettings.CodeFolder)),
		(ScriptFolder.Tests, nameof(DbLiveSettings.TestsFolder), ToFolder(projectSettings.TestsFolder)),
		(ScriptFolder.BeforeDeploy, nameof(DbLiveSettings.BeforeDeployFolder), ToFolder(projectSettings.BeforeDeployFolder)),
		(ScriptFolder.AfterDeploy, nameof(DbLiveSettings.AfterDeployFolder), ToFolder(projectSettings.AfterDeployFolder))
	];

	/// <summary>
	/// The project folders the file is in, as settings: <c>CodeFolder: "Code"</c>.
	/// </summary>
	private static IReadOnlyList<string> GetProjectFoldersOf(string relativePath, IReadOnlyList<(ScriptFolder Type, string Setting, string Folder)> projectFolders) =>
	[
		.. projectFolders
			.Where(folder => IsInFolder(relativePath, folder.Folder))
			.Select(folder => $"{folder.Setting}: \"{folder.Folder}\"")
	];

	/// <summary>
	/// A file DbLive never reads: outside the project folders and not the root settings.json.
	/// </summary>
	private static bool IsOutsideProjectFolders(string relativePath, IReadOnlyList<(ScriptFolder Type, string Setting, string Folder)> projectFolders) =>
		!projectFolders.Any(folder => IsInFolder(relativePath, folder.Folder))
		&& !IsRootSettingsFile(relativePath)
		&& !IsHidden(relativePath);

	private static bool IsRootSettingsFile(string relativePath) =>
		relativePath.Equals(SettingsAccessor.SettingsFileName, StringComparison.OrdinalIgnoreCase);

	/// <summary>
	/// A hidden file or a file of a hidden folder (.DS_Store, .gitkeep, .vs/): tools create them without asking, so the checks of
	/// the project folders skip them.
	/// </summary>
	private static bool IsHidden(string relativePath) => relativePath.Split('/').Any(name => name.StartsWith('.'));

	/// <summary>
	/// The settings of a tool, <c>Code/.vscode/settings.json</c>, not a settings file in the wrong folder.
	/// </summary>
	private static bool IsHiddenSettingsFile(string relativePath, ScriptFolder folder) =>
		folder != ScriptFolder.Migrations && ScriptFileNameParser.IsJson(relativePath) && IsHidden(relativePath);

	/// <summary>
	/// A folder from the settings ("Code", "db\Code", "/Code/") as a relative path: "Code", "db/Code".
	/// </summary>
	private static string ToFolder(string folder) => folder.Replace('\\', '/').Trim('/');

	private static string Combine(string folder, string relativePath) =>
		folder.Length == 0 ? relativePath
		: relativePath.Length == 0 ? folder
		: $"{folder}/{relativePath}";

	private static bool IsInFolder(string relativePath, string folder) =>
		folder.Length == 0
		|| (relativePath.Length > folder.Length
			&& relativePath[folder.Length] == '/'
			&& relativePath.StartsWith(folder, StringComparison.OrdinalIgnoreCase));

	private static string GetFolder(string relativePath)
	{
		int separatorIndex = relativePath.LastIndexOf('/');
		return separatorIndex < 0 ? "" : relativePath[..separatorIndex];
	}
}
