using System.Globalization;

namespace DbLive.Project;

internal static class MigrationFileNameParser
{
	public static MigrationItemInfo GetMigrationInfo(string relativePath)
	{
		string fileName = Path.GetFileName(relativePath);
		string fileExtension = Path.GetExtension(fileName);
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(fileName);
		string[] fileParts = fileNameWithoutExtension.Split('.');

		string migrationFilePart2 = fileParts.Length > 1 ? fileParts[1] : "";
		string migrationFilePart3 = fileParts.Length > 2 ? fileParts[2] : "";
		string migrationFilePart4 = fileParts.Length > 3 ? fileParts[3] : "";

		ThrowIfUndo(relativePath);

		MigrationItemType? migrationType = GetScriptType(migrationFilePart2);

		long version = GetVersion(relativePath);

		if (IsExtension(fileExtension, ".json"))
		{
			// <version>.settings.json was one settings file for the whole version.
			if (IsSettingsPart(migrationFilePart2))
			{
				throw new ObsoleteMigrationSettingsFileException(relativePath, GetVersionPart(relativePath));
			}

			if (!migrationType.HasValue || !IsSettingsPart(migrationFilePart3))
			{
				throw new UnknownMigrationSettingsException(relativePath);
			}

			return new MigrationItemInfo()
			{
				Version = version,
				MigrationItemType = MigrationItemTypeMapper.GetSettingsType(migrationType.Value),
				Name = migrationFilePart4,
				RelativePath = relativePath
			};
		}

		// a .sql file: only .sql and .json files reach the parser (GetMigrationsAsync reads only them, the providers embed only
		// SQL\**\*.sql). Without a type it is a migration, and its second part is the name: "003.create-users.sql".
		return new MigrationItemInfo()
		{
			Version = version,
			MigrationItemType = migrationType ?? MigrationItemType.Migration,
			Name = migrationType.HasValue ? migrationFilePart3 : migrationFilePart2,
			RelativePath = relativePath
		};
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
	/// DbLive has no undo scripts: an undo file left in the project would run as a migration named "undo" and undo its own version,
	/// an undo settings file would be an unknown settings file, and <c>007.undo.test.sql</c> a test.
	/// </summary>
	/// <exception cref="UndoNotSupportedException">The type of the file is <c>undo</c> or <c>u</c>.</exception>
	public static void ThrowIfUndo(string relativePath)
	{
		string[] fileParts = Path.GetFileNameWithoutExtension(relativePath).Split('.');

		if (fileParts.Length > 1 && fileParts[1].ToLowerInvariant() is "undo" or "u")
		{
			throw new UndoNotSupportedException(relativePath);
		}
	}

	/// <summary>
	/// The type that a part of a file name stands for, ignoring case: <c>migration</c>, <c>m</c>, <c>breaking</c>, <c>b</c>. Null for any other part.
	/// </summary>
	public static MigrationItemType? GetScriptType(string filePart) => filePart.ToLowerInvariant() switch
	{
		"migration" => MigrationItemType.Migration,
		"m" => MigrationItemType.Migration,
		"breaking" => MigrationItemType.Breaking,
		"b" => MigrationItemType.Breaking,
		_ => null
	};

	private static bool IsSettingsPart(string filePart)
		=> filePart.ToLowerInvariant() is "settings" or "s";

	/// <summary>
	/// Ignoring case, like the file patterns that found the file: "001.migration.SQL" is a migration.
	/// </summary>
	private static bool IsExtension(string fileExtension, string expectedExtension)
		=> fileExtension.Equals(expectedExtension, StringComparison.OrdinalIgnoreCase);
}
