using System.Globalization;
using static DbLive.Project.ScriptFileNameParser;

namespace DbLive.Project;

/// <summary>
/// The names of the files of the Migrations folder: <c>&lt;version&gt;.[&lt;name&gt;.]&lt;type&gt;.sql</c>, where a migration may leave
/// out its type, and <c>&lt;name of the script&gt;.settings.json</c>. A name has no dots.
/// </summary>
internal static class MigrationFileNameParser
{
	/// <summary>
	/// The <c>.sql</c> and <c>.json</c> files, the scripts and tests in the order of the paths, then the settings files. A settings file
	/// has the name of its script, so its right name is known only with all files of its version.
	/// </summary>
	/// <exception cref="InvalidMigrationVersionException">The version of a file is not a number.</exception>
	/// <exception cref="UndoNotSupportedException">A file is an undo script.</exception>
	public static IReadOnlyList<ScriptFile> Parse(IReadOnlyList<string> relativePaths)
	{
		List<ScriptFile> scripts = [];
		List<(string RelativePath, long Version)> settingsFiles = [];

		foreach (string relativePath in relativePaths)
		{
			if (!IsSql(relativePath) && !IsJson(relativePath))
			{
				continue;
			}

			ThrowIfUndo(relativePath);

			// before the name: "setup.test.sql" lacks its version, not its name.
			long version = GetVersion(relativePath);

			if (IsSql(relativePath))
			{
				scripts.Add(ParseScript(relativePath, version));
			}
			else
			{
				settingsFiles.Add((relativePath, version));
			}
		}

		ILookup<long, ScriptFile> scriptsByVersion = scripts.ToLookup(s => s.Version);

		return [.. scripts, .. settingsFiles.Select(s => ParseSettings(s.RelativePath, s.Version, [.. scriptsByVersion[s.Version]]))];
	}

	/// <summary>
	/// The version part of the file name as written, leading zeros included: the text before the first dot ("001" of "001.migration.sql").
	/// </summary>
	public static string GetVersionPart(string relativePath) => Path.GetFileName(relativePath).Split('.')[0];

	/// <exception cref="InvalidMigrationVersionException">The version part is not digits only, or the number is too large.</exception>
	public static long GetVersion(string relativePath)
	{
		string versionPart = GetVersionPart(relativePath);

		// digits only, in any culture: no sign, no spaces, no culture's minus sign.
		if (!long.TryParse(versionPart, NumberStyles.None, CultureInfo.InvariantCulture, out long version))
		{
			string errorMessage = versionPart.Length > 0 && versionPart.All(char.IsAsciiDigit)
				? $"The version '{versionPart}' is larger than {long.MaxValue.ToString(CultureInfo.InvariantCulture)}."
				: $"The version part '{versionPart}' must be digits only.";
			throw new InvalidMigrationVersionException(relativePath, errorMessage);
		}

		return version;
	}

	/// <summary>
	/// The name that makes a file a migration without a type in its name, when its author did not mean the type:
	/// <c>005.phones.test.sql</c> → <c>005.phones-test.sql</c>. An applied migration is found by its version and type, so the new name
	/// changes nothing in the database.
	/// </summary>
	public static string GetMigrationName(string relativePath)
	{
		string[] parts = GetParts(relativePath);
		return GetScriptName(ScriptFileType.Migration, parts[0], parts[1..]);
	}

	private static ScriptFile ParseScript(string relativePath, long version)
	{
		string[] parts = GetParts(relativePath);
		string versionPart = parts[0];
		string[] names = [.. parts[1..].Where(name => !string.IsNullOrWhiteSpace(name))];

		if (names.Length == parts.Length - 1 && GetValidType(names) is (ScriptFileType validType, string name))
		{
			return new ScriptFile
			{
				Folder = ScriptFolder.Migrations,
				RelativePath = relativePath,
				Version = version,
				Type = validType,
				Name = name
			};
		}

		(ScriptFileType type, string newFileName, string problem) = FindProblem(versionPart, names);

		return new ScriptFile
		{
			Folder = ScriptFolder.Migrations,
			RelativePath = relativePath,
			Version = version,
			Type = type,
			NewFileName = newFileName,
			Problem = problem
		};
	}

	/// <summary>
	/// The type and the name of a file with a valid name, null for any other. The type is a full word and the last part, and is not a name:
	/// <c>007.breaking.test.sql</c> is neither a breaking script nor a test.
	/// </summary>
	/// <param name="names">The parts of the file name after the version.</param>
	private static (ScriptFileType Type, string Name)? GetValidType(string[] names) => names switch
	{
		[var type] when Is(type, "migration") => (ScriptFileType.Migration, ""),
		[var type] when Is(type, "breaking") => (ScriptFileType.Breaking, ""),
		[var name] when !IsTypeWord(name) => (ScriptFileType.Migration, name),
		[var name, var type] when !IsTypeWord(name) && Is(type, "migration") => (ScriptFileType.Migration, name),
		[var name, var type] when !IsTypeWord(name) && Is(type, "breaking") => (ScriptFileType.Breaking, name),
		[var name, var type] when Is(name, "setup") && Is(type, "test") => (ScriptFileType.TestSetup, name),
		[var name, var type] when !IsTypeWord(name) && Is(type, "test") => (ScriptFileType.Test, name),
		_ => null
	};

	/// <summary>
	/// The type that the author of a wrong name most likely meant, the right name for it, and what to tell the author.
	/// </summary>
	/// <param name="version">The version as the file has it, with its leading zeros.</param>
	/// <param name="names">The parts of the file name after the version, without the empty ones.</param>
	private static (ScriptFileType Type, string NewFileName, string Problem) FindProblem(string version, string[] names)
	{
		// "007.sql"
		if (names.Length == 0)
		{
			string newFileName = $"{version}.migration.sql";
			return (ScriptFileType.Migration, newFileName, $"a migration needs a name or its type: '{version}.<name>.sql' or '{newFileName}'.");
		}

		string first = names[0];
		string last = names[^1];

		// "007.test.phones.breaking.sql": the last part is the type of a script, so the first one belongs to the name. Under the name of a
		// migration the breaking script would run before the application is replaced.
		bool isScript = names.Length > 2 && GetScriptType(last) is not null;

		if (!isScript && (IsTestWord(first) || IsTestWord(last) || (names.Length > 1 && (Is(last, "tests") || Is(last, "spec")))))
		{
			return FindTestProblem(version, names);
		}

		string migrationName = GetScriptName(ScriptFileType.Migration, version, names);

		// "007.b.drop-phone.sql", "007.m.sql": the names of DbLive 2, the type first and its short forms.
		if (GetScriptType(first) is ScriptFileType firstType)
		{
			bool hasLastType = names.Length > 1 && GetScriptType(last) is not null;
			string[] ownNames = hasLastType ? names[1..^1] : names[1..];
			string newFileName = GetScriptName(firstType, version, ownNames);

			return (
				firstType,
				newFileName,
				hasLastType && GetScriptType(last) != firstType
					? "the name has two types. "
						+ $"The migration is '{GetScriptName(ScriptFileType.Migration, version, ownNames)}', "
						+ $"the breaking script '{GetScriptName(ScriptFileType.Breaking, version, ownNames)}'."
					: firstType == ScriptFileType.Migration
						? $"a migration is '{version}.<name>.sql', and a type is not the first part of the name: '{newFileName}'."
						: $"the type is a full word and the last part of the name: '{newFileName}'."
			);
		}

		if (GetScriptType(last) is ScriptFileType lastType)
		{
			string newFileName = GetScriptName(lastType, version, names[..^1]);

			return (
				lastType,
				newFileName,
				lastType == ScriptFileType.Migration
					? $"a migration is '{version}.<name>.sql', without a dot in its name: '{newFileName}'."
					// DbLive 2 took such a file for a migration, and it may be applied as one.
					: $"a breaking script is '{version}.<name>.breaking.sql', without a dot in its name: '{newFileName}'. "
						+ $"If the file is the migration, name it '{migrationName}'."
			);
		}

		string problem =
			// a down script under the name of a migration undoes its own version.
			Is(last, "down") ? $"'down' is an undo script in other tools, and DbLive has none: delete the file. Only if it is the migration, name it '{migrationName}'."
			: Is(last, "setup") ? $"the data of the tests of a version is '{version}.setup.test.sql'. If the file is the migration, name it '{migrationName}'."
			: names.Length == 1 ? $"the name has an empty part: '{migrationName}'."
			: $"'{last}' is not a type, and a name has no dots. A migration is '{migrationName}', "
				+ $"a breaking script '{version}.<name>.breaking.sql', a test '{version}.<name>.test.sql'.";

		return (ScriptFileType.Migration, migrationName, problem);
	}

	/// <summary>
	/// A name that looks like the one of a test and is not valid. Read as a migration, the file would bring its test data into production.
	/// </summary>
	private static (ScriptFileType Type, string NewFileName, string Problem) FindTestProblem(string version, string[] names)
	{
		string first = names[0];
		string setupName = $"{version}.setup.test.sql";

		// no name for a migration here: test data renamed to a migration goes to production.
		if (names.Any(name => Is(name, "setup")))
		{
			return (
				ScriptFileType.TestSetup,
				setupName,
				$"the data of the tests of a version is one file for all of them, '{setupName}'."
			);
		}

		int nameStart = IsTestWord(first) ? 1 : 0;
		bool isTypeLast = names.Length > nameStart && (IsTestWord(names[^1]) || Is(names[^1], "tests") || Is(names[^1], "spec"));
		string testName = string.Join('-', names[nameStart..(isTypeLast ? ^1 : ^0)]);

		// "007.b.test.sql": DbLive 2 read it as a breaking script with the name "test". "007.test.breaking.sql" has the two types too.
		ScriptFileType? typeInName = GetScriptType(first) ?? GetScriptType(names[^1]);
		ScriptFileType scriptType = typeInName ?? ScriptFileType.Migration;
		string scriptName = GetScriptName(scriptType, version, typeInName is null ? names : []);
		string otherwise = $" If the file is the {(scriptType == ScriptFileType.Breaking ? "breaking script" : "migration")}, name it '{scriptName}'.";

		if (testName.Length == 0 || IsTypeWord(testName) || IsUndoWord(testName))
		{
			return (
				scriptType,
				scriptName,
				$"a test needs a name: '{version}.<name>.test.sql', or '{setupName}' for the data of the tests.{otherwise}"
			);
		}

		string newFileName = $"{version}.{testName}.test.sql";
		string breakingHint = scriptType == ScriptFileType.Breaking
			? " A test runs before the breaking script of its version: a breaking script has no test."
			: "";

		return (
			ScriptFileType.Test,
			newFileName,
			$"a test is '{version}.<name>.test.sql', without a dot in its name: '{newFileName}'.{breakingHint}{otherwise}"
		);
	}

	/// <summary>
	/// A settings file has the name of its script, <c>.settings.json</c> in place of <c>.sql</c>. The script may be in another folder:
	/// the version binds the files. When the name of the script is wrong too, the settings file takes the right one, so both are
	/// renamed at once.
	/// </summary>
	/// <param name="relativePath">The path of the file.</param>
	/// <param name="version">Its version.</param>
	/// <param name="versionScripts">The <c>.sql</c> files of the version.</param>
	private static ScriptFile ParseSettings(string relativePath, long version, IReadOnlyList<ScriptFile> versionScripts)
	{
		string[] parts = GetParts(relativePath);

		ScriptFileType scriptType = parts[1..].Any(part => GetScriptType(part) == ScriptFileType.Breaking)
			? ScriptFileType.Breaking
			: ScriptFileType.Migration;

		ScriptFile file = new()
		{
			Folder = ScriptFolder.Migrations,
			RelativePath = relativePath,
			Version = version,
			Type = scriptType == ScriptFileType.Breaking ? ScriptFileType.BreakingSettings : ScriptFileType.MigrationSettings
		};

		ScriptFile[] scripts = [.. versionScripts.Where(s => s.Type == scriptType)];

		if (Is(parts[^1], "settings"))
		{
			ScriptFile script = ParseScript($"{string.Join('.', parts[..^1])}.sql", version);

			// without a script of its type the file waits for the checks of the version: the script is missing, not the name wrong.
			if (scripts.Any(s => Is(s.RightFileName, script.RelativePath))
				|| (scripts.Length == 0 && script.Problem is null && script.Type == scriptType))
			{
				return file with { Name = script.Name };
			}
		}

		string rightScriptName = scripts.Length > 0 ? scripts[0].RightFileName : GetScriptName(scriptType, parts[0], []);
		string newFileName = $"{Path.GetFileNameWithoutExtension(rightScriptName)}.settings.json";

		// "007.settings.json" of DbLive 1.
		string versionSettingsHint = parts.Length > 1 && (Is(parts[1], "settings") || Is(parts[1], "s"))
			? " It is not for the whole version: the breaking script has a settings file of its own. The key MigrationTimeout is Timeout now."
			: "";

		return file with
		{
			NewFileName = newFileName,
			Problem = $"a settings file has the name of its script: '{newFileName}' for '{rightScriptName}'.{versionSettingsHint}"
		};
	}

	/// <summary>
	/// The file name of a migration or breaking script. Its parts become one name without dots; when there is none, or only the word of
	/// a type, the name of the file is its type.
	/// </summary>
	private static string GetScriptName(ScriptFileType type, string version, string[] names)
	{
		string name = string.Join('-', names.Where(n => !string.IsNullOrWhiteSpace(n)));
		bool hasName = name.Length > 0 && !IsTypeWord(name) && !IsUndoWord(name);

		return type == ScriptFileType.Breaking
			? (hasName ? $"{version}.{name}.breaking.sql" : $"{version}.breaking.sql")
			: (hasName ? $"{version}.{name}.sql" : $"{version}.migration.sql");
	}

	/// <summary>
	/// DbLive has no undo scripts: an undo file left in the project would run as a migration and undo its own version. The word is the
	/// first or the last part after the version: <c>007.undo.sql</c>, <c>007.phones.undo.sql</c>, <c>007.undo.settings.json</c>. An empty
	/// part does not count: <c>007..undo..sql</c>.
	/// </summary>
	/// <exception cref="UndoNotSupportedException"/>
	private static void ThrowIfUndo(string relativePath)
	{
		string[] names = [.. GetParts(relativePath)[1..].Where(name => !string.IsNullOrWhiteSpace(name))];

		if (IsJson(relativePath) && names.Length > 0 && (Is(names[^1], "settings") || Is(names[^1], "s")))
		{
			names = names[..^1];
		}

		if (names.Length > 0 && (IsUndoWord(names[0]) || IsUndoWord(names[^1])))
		{
			throw new UndoNotSupportedException(
				relativePath,
				IsSql(relativePath) && !IsUndoWord(names[0]) ? GetMigrationName(relativePath) : null
			);
		}
	}

	/// <summary>
	/// The script that a part of a name stands for, the short forms of DbLive 2 included. Null for any other part.
	/// </summary>
	private static ScriptFileType? GetScriptType(string part) =>
		Is(part, "migration") || Is(part, "m") ? ScriptFileType.Migration
		: Is(part, "breaking") || Is(part, "b") ? ScriptFileType.Breaking
		: null;

	private static bool IsTestWord(string part) => Is(part, "test") || Is(part, "t");

	private static bool IsTypeWord(string part) => GetScriptType(part) is not null || IsTestWord(part);

	private static bool IsUndoWord(string part) => Is(part, "undo") || Is(part, "u");
}
