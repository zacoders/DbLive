namespace DbLive.Project;

/// <summary>
/// The names of the files of all project folders: <c>[&lt;version&gt;.][&lt;name&gt;.]&lt;type&gt;.sql</c>. The type is the last part of
/// the name in every folder and a full word. A name that DbLive does not recognize is an error, never a file of another type: a
/// breaking script read as a migration drops the column while the previous application still runs, and a test read as code leaves its
/// rows in the database.
/// </summary>
internal static class ScriptFileNameParser
{
	/// <summary>
	/// The files of the folder that DbLive reads, each with its type or with what is wrong with its name (<see cref="ScriptFile.Problem"/>).
	/// Other files (<c>readme.md</c>) are left out.
	/// </summary>
	/// <param name="folder">The folder of the files.</param>
	/// <param name="relativePaths">All files of the folder and its subfolders.</param>
	/// <exception cref="InvalidMigrationVersionException">The version of a file of the Migrations folder is not a number.</exception>
	/// <exception cref="UndoNotSupportedException">The Migrations folder has an undo script.</exception>
	public static IReadOnlyList<ScriptFile> Parse(ScriptFolder folder, IReadOnlyList<string> relativePaths) =>
		folder == ScriptFolder.Migrations
			? MigrationFileNameParser.Parse(relativePaths)
			: [.. relativePaths.Select(path => ParseFile(folder, path)).OfType<ScriptFile>()];

	/// <summary>
	/// The files with a wrong name, each with what is wrong and the right name. When another file has the right name already, or gets it
	/// too, the text says so: a rename would overwrite that file. DbLive 2 took <c>GetUser.b.sql</c> next to <c>GetUser.breaking.sql</c>.
	/// </summary>
	/// <param name="files">All files of the project folders.</param>
	public static IReadOnlyList<(string RelativePath, string Problem)> GetProblems(IReadOnlyList<ScriptFile> files)
	{
		ILookup<string, ScriptFile> filesByRightPath = files.ToLookup(GetRightPath, StringComparer.OrdinalIgnoreCase);

		return
		[
			.. files
				.Where(file => file.Problem is not null)
				.OrderBy(file => file.Folder)
				.ThenBy(file => file.RelativePath, StringComparer.OrdinalIgnoreCase)
				.Select(file => (file.RelativePath, $"{file.Problem}{GetSameNameHint(file, [.. filesByRightPath[GetRightPath(file)].Where(f => f != file)])}"))
		];
	}

	private static string GetRightPath(ScriptFile file) =>
		$"{file.RelativePath[..^Path.GetFileName(file.RelativePath).Length]}{file.RightFileName}";

	private static string GetSameNameHint(ScriptFile file, IReadOnlyList<ScriptFile> sameNameFiles)
	{
		if (sameNameFiles.Count == 0)
		{
			return "";
		}

		string advice = (file.Folder, file.Type) switch
		{
			(_, ScriptFileType.TestSetup) => "join the files",
			(ScriptFolder.Migrations, ScriptFileType.Test) => "give one of them another name",
			(ScriptFolder.Migrations, _) => "a version has one file of each type, so keep one of them",
			(ScriptFolder.Code, ScriptFileType.Test) => "add a part to one of the names, '<object>.<case>.test.sql'",
			(ScriptFolder.Code, ScriptFileType.Breaking) => "add a part to one of the names, '<object>.<part>.breaking.sql'",
			_ => "give one of them another name"
		};

		return $" Do not overwrite {string.Join(", ", sameNameFiles.Select(f => $"'{f.RelativePath}'"))}, which "
			+ $"{(sameNameFiles.Any(f => f.Problem is null) ? "has" : "gets")} this name too: {advice}.";
	}

	private static ScriptFile? ParseFile(ScriptFolder folder, string relativePath)
	{
		if (IsJson(relativePath))
		{
			return FindSettingsFile(folder, relativePath);
		}

		if (!IsSql(relativePath))
		{
			return null;
		}

		return folder == ScriptFolder.Code
			? CodeFileNameParser.Parse(relativePath)
			: ParseOtherFolder(folder, relativePath);
	}

	/// <summary>
	/// The Tests, BeforeDeploy and AfterDeploy folders take any name but the one of a type that they do not have.
	/// </summary>
	private static ScriptFile ParseOtherFolder(ScriptFolder folder, string relativePath)
	{
		string[] parts = GetParts(relativePath);
		bool isBreaking = Is(parts[^1], "breaking");
		bool isTest = parts.Length > 1 && Is(parts[^1], "test");

		if (isBreaking || (isTest && folder != ScriptFolder.Tests))
		{
			string where = isBreaking
				? "a breaking script is in the Code folder, '<object>.breaking.sql', or in the Migrations folder, '<version>.<name>.breaking.sql'."
				: "a test is in the Tests folder, or in the Code folder next to its object, '<object>.test.sql'.";

			string fileKind = folder == ScriptFolder.Tests ? "a test" : $"an ordinary {folder} script";

			// "breaking.sql" has no other part to join.
			string? newFileName = parts.Length > 1 ? $"{JoinLastTwo(parts)}.sql" : null;

			return new ScriptFile
			{
				Folder = folder,
				RelativePath = relativePath,
				Type = folder == ScriptFolder.Tests ? ScriptFileType.Test : ScriptFileType.FolderScript,
				NewFileName = newFileName,
				Problem = $"{where} Move the file there. If it is {fileKind}, "
					+ (newFileName is null ? "give it another name." : $"name it '{newFileName}'.")
			};
		}

		return new ScriptFile
		{
			Folder = folder,
			RelativePath = relativePath,
			Type = folder != ScriptFolder.Tests ? ScriptFileType.FolderScript
				: IsTestSetup(parts) ? ScriptFileType.TestSetup
				: ScriptFileType.Test
		};
	}

	/// <summary>
	/// Only a script of the Migrations folder has a settings file. Anywhere else the file would be ignored, and its author would not know.
	/// </summary>
	private static ScriptFile? FindSettingsFile(ScriptFolder folder, string relativePath)
	{
		string[] parts = GetParts(relativePath);

		if (!Is(parts[^1], "settings"))
		{
			return null;
		}

		return new ScriptFile
		{
			Folder = folder,
			RelativePath = relativePath,
			Type = ScriptFileType.MigrationSettings,
			Problem = "DbLive does not read this file: only the scripts of the Migrations folder have settings files of their own, "
				+ "and the settings of the project are 'settings.json' in the root of the scripts folder. Move its settings there, or delete the file."
		};
	}

	/// <summary>
	/// The parts of the file name without its extension: <c>dbo</c>, <c>GetUser</c>, <c>test</c> of <c>dbo.GetUser.test.sql</c>.
	/// </summary>
	public static string[] GetParts(string relativePath) => Path.GetFileNameWithoutExtension(relativePath).Split('.');

	/// <summary>
	/// <c>setup.test.sql</c>.
	/// </summary>
	public static bool IsTestSetup(string[] parts) => parts.Length == 2 && Is(parts[0], "setup") && Is(parts[1], "test");

	/// <summary>
	/// The name without its last dot, so that the last part is not a type any more: <c>statuses-test</c> of <c>statuses.test</c>.
	/// </summary>
	public static string JoinLastTwo(string[] parts) => string.Join('.', [.. parts[..^2], $"{parts[^2]}-{parts[^1]}"]);

	// ignoring case, in every culture: "001.BREAKING.SQL" is a breaking script also in tr-TR.
	public static bool Is(string part, string word) => part.Equals(word, StringComparison.OrdinalIgnoreCase);

	public static bool IsSql(string relativePath) => Is(Path.GetExtension(relativePath), ".sql");

	public static bool IsJson(string relativePath) => Is(Path.GetExtension(relativePath), ".json");
}
