using System.Globalization;

namespace DbLive.Tests.Project;

public class MigrationFileNameParserTests
{
	[Fact]
	public void Throws_When_Version_Is_Not_Number()
	{
		Assert.Throws<InvalidMigrationVersionException>(() =>
			Parse("abc.migration.sql"));
	}

	[Theory]
	[InlineData("+001.migration.sql")] // would be version 1 next to 001.migration.sql
	[InlineData("-5.migration.sql")]
	[InlineData(" 001.migration.sql")]
	[InlineData("001 .migration.sql")]
	public void Throws_When_Version_Is_Not_Only_Digits(string file)
	{
		Assert.Throws<InvalidMigrationVersionException>(() => Parse(file));
	}

	[Fact]
	public void Invalid_Version_Message_Names_The_File_And_The_Version_Part()
	{
		InvalidMigrationVersionException ex = Assert.Throws<InvalidMigrationVersionException>(
			() => Parse("Migrations/_Old/+001.migration.sql"));

		Assert.Equal("Invalid migration version in file 'Migrations/_Old/+001.migration.sql'. The version part '+001' must be digits only.", ex.Message);
		// the same values as the timestamp check gives (MigrationVersionValidatorTests).
		Assert.Equal("Migrations/_Old/+001.migration.sql", ex.RelativePath);
		Assert.Equal("+001.migration.sql", ex.FileName);
	}

	[Theory]
	[InlineData("12345678901234567890")] // 20 digits
	[InlineData("9223372036854775808")] // long.MaxValue + 1
	public void Version_Larger_Than_Long_Is_Not_Called_Not_Digits(string version)
	{
		InvalidMigrationVersionException ex = Assert.Throws<InvalidMigrationVersionException>(
			() => Parse($"Migrations/{version}.migration.sql"));

		Assert.Equal(
			$"Invalid migration version in file 'Migrations/{version}.migration.sql'. The version '{version}' is larger than 9223372036854775807.",
			ex.Message
		);
	}

	[Fact]
	public void Version_Of_Long_MaxValue_And_Leading_Zeros_Is_Parsed()
	{
		Assert.Equal(long.MaxValue, Parse("9223372036854775807.migration.sql").Version);
		Assert.Equal(1, Parse("000000000000000000001.migration.sql").Version);
	}

	[Theory]
	[InlineData(".migration.sql", "")]
	[InlineData("１２.migration.sql", "１２")] // full-width digits are not digits of a version
	public void Empty_Or_Non_Ascii_Version_Is_Not_Digits(string file, string versionPart)
	{
		InvalidMigrationVersionException ex = Assert.Throws<InvalidMigrationVersionException>(
			() => Parse(file));

		Assert.EndsWith($"The version part '{versionPart}' must be digits only.", ex.Message);
	}

	[Theory]
	[InlineData("001.undo.sql")]
	[InlineData("001.u.sql")]
	[InlineData("001.U.Sql")]
	[InlineData("001.undo.drop-orders.sql")]
	[InlineData("001.undo.settings.json")]
	[InlineData("001.u.s.json")]
	[InlineData("001.Undo.Settings.json")]
	[InlineData("001.undo.json")]
	[InlineData("Old/001.undo.sql")]
	// DbLive 2 took these for migrations
	[InlineData("001.phones.undo.sql")]
	[InlineData("001.phones.u.sql")]
	[InlineData("001.migration.undo.sql")]
	[InlineData("001.phones.undo.settings.json")]
	// an empty part next to the word (1020)
	[InlineData("001..undo..sql")]
	[InlineData("001..undo.sql")]
	[InlineData("001.phones.undo..sql")]
	[InlineData("001.undo..settings.json")]
	public void Throws_When_File_Is_Undo_Script(string file)
	{
		// run as a migration, the file would undo its own version.
		UndoNotSupportedException ex = Assert.Throws<UndoNotSupportedException>(() => Parse(file));

		Assert.Equal(file, ex.RelativePath);
		Assert.StartsWith($"{file} is an undo script.", ex.Message);
		Assert.Contains("delete the file", ex.Message);
		Assert.Contains("Roll back a release", ex.Message);
	}

	[Theory]
	[InlineData("001.phones.undo.sql", "001.phones-undo.sql")]
	[InlineData("001.phones.undo..sql", "001.phones-undo.sql")]
	[InlineData("001.undo.sql", null)]
	[InlineData("001..undo..sql", null)]
	[InlineData("001.phones.undo.settings.json", null)]
	public void Undo_Script_That_Was_A_Migration_In_DbLive_2_Gets_Its_New_Name(string file, string? migrationName)
	{
		// an applied migration must stay in the project, so "delete the file" is wrong for it.
		UndoNotSupportedException ex = Assert.Throws<UndoNotSupportedException>(() => Parse(file));

		if (migrationName is null)
		{
			Assert.DoesNotContain("name it", ex.Message);
		}
		else
		{
			Assert.EndsWith($"If the file is the migration of its version, do not delete it: name it '{migrationName}'.", ex.Message);
		}
	}

	// the scripts of version 7, its settings file, the name that the settings file has to have. Null: the name is right.
	[Theory]
	[InlineData("007.phones.sql", "007.phones.settings.json", null)]
	[InlineData("007.phones.sql", "Old/007.Phones.SETTINGS.Json", null)]
	[InlineData("007.migration.sql", "007.migration.settings.json", null)]
	[InlineData("007.phones.migration.sql", "007.phones.migration.settings.json", null)]
	[InlineData("007.settings.sql", "007.settings.settings.json", null)]
	[InlineData("007.phones.sql", "007.migration.settings.json", "007.phones.settings.json")]
	[InlineData("007.phones.sql", "007.other.settings.json", "007.phones.settings.json")]
	[InlineData("007.phones.sql", "007.phones.migration.settings.json", "007.phones.settings.json")]
	[InlineData("007.phones.migration.sql", "007.phones.settings.json", "007.phones.migration.settings.json")]
	[InlineData("007.phones.sql", "7.phones.settings.json", "007.phones.settings.json")]
	[InlineData("007.phones.sql", "007.m.s.json", "007.phones.settings.json")]
	[InlineData("007.phones.sql", "007.m.settings.json", "007.phones.settings.json")]
	[InlineData("007.phones.sql", "007.m.s.phones.json", "007.phones.settings.json")]
	[InlineData("007.phones.sql", "007.phones.json", "007.phones.settings.json")]
	[InlineData("007.phones.sql", "007.config.json", "007.phones.settings.json")]
	// a wrong name of the script too: both get their right names at once.
	[InlineData("007.m.phones.sql", "007.m.s.json", "007.phones.settings.json")]
	[InlineData("007.m.phones.sql", "007.phones.settings.json", null)]
	[InlineData("007.m.sql", "007.migration.settings.json", null)]
	[InlineData("007.dbo.Users.sql", "007.dbo.Users.settings.json", "007.dbo-Users.settings.json")]
	public void Settings_File_Has_The_Name_Of_Its_Migration(string script, string settings, string? rightName)
	{
		AssertSettings([script, "007.breaking.sql"], settings, ScriptFileType.MigrationSettings, rightName);
		AssertSettings([script], settings, ScriptFileType.MigrationSettings, rightName);
	}

	[Theory]
	[InlineData("007.breaking.sql", "007.breaking.settings.json", null)]
	[InlineData("007.drop-phone.breaking.sql", "007.drop-phone.breaking.settings.json", null)]
	[InlineData("007.drop-phone.breaking.sql", "007.breaking.settings.json", "007.drop-phone.breaking.settings.json")]
	[InlineData("007.breaking.sql", "007.b.s.json", "007.breaking.settings.json")]
	[InlineData("007.breaking.sql", "007.breaking.s.json", "007.breaking.settings.json")]
	[InlineData("007.breaking.sql", "007.breaking.json", "007.breaking.settings.json")]
	[InlineData("007.b.drop-phone.sql", "007.b.settings.json", "007.drop-phone.breaking.settings.json")]
	[InlineData("007.test.phones.breaking.sql", "007.test.phones.breaking.settings.json", "007.test-phones.breaking.settings.json")]
	public void Settings_File_Has_The_Name_Of_Its_Breaking_Script(string script, string settings, string? rightName)
	{
		AssertSettings(["007.phones.sql", script], settings, ScriptFileType.BreakingSettings, rightName);
	}

	private static void AssertSettings(string[] scripts, string settings, ScriptFileType type, string? rightName)
	{
		ScriptFile file = MigrationFileNameParser.Parse([.. scripts, settings])[^1];

		Assert.Equal(settings, file.RelativePath);
		Assert.Equal(type, file.Type);
		Assert.Equal(rightName, file.NewFileName);
		if (rightName is null)
		{
			Assert.Null(file.Problem);
		}
		else
		{
			Assert.StartsWith($"a settings file has the name of its script: '{rightName}' for '", file.Problem);
		}
	}

	/// <summary>The checks of the version say that the script is missing, so its settings file with a valid name is no wrong name.</summary>
	[Theory]
	[InlineData("007.breaking.settings.json", null)]
	[InlineData("007.drop-phone.breaking.settings.json", null)]
	[InlineData("007.b.s.json", "007.breaking.settings.json")]
	[InlineData("007.a.b.breaking.settings.json", "007.breaking.settings.json")]
	[InlineData("007.phones-moved.breaking.test.settings.json", "007.breaking.settings.json")]
	public void Settings_File_Without_A_Script(string settings, string? rightName)
	{
		ScriptFile file = MigrationFileNameParser.Parse(["007.phones.sql", settings])[^1];

		Assert.Equal(ScriptFileType.BreakingSettings, file.Type);
		Assert.Equal(rightName, file.NewFileName);
		Assert.Equal(rightName is null, file.Problem is null);
	}

	[Theory]
	[InlineData("007.settings.json")]
	[InlineData("007.s.json")]
	public void Settings_File_Of_The_Whole_Version_From_DbLive_1(string settings)
	{
		ScriptFile file = MigrationFileNameParser.Parse(["007.phones.sql", settings])[^1];

		Assert.Equal("007.phones.settings.json", file.NewFileName);
		Assert.Contains("the breaking script has a settings file of its own. The key MigrationTimeout is Timeout now.", file.Problem);
	}

	[Fact]
	public void Parses_Timestamp_Version()
	{
		ScriptFile result = Parse("20250621143000.migration.sql");

		Assert.Equal(20250621143000L, result.Version);
		Assert.Equal(ScriptFileType.Migration, result.Type);
	}

	[Theory]
	[InlineData("Migrations/_Old/020260808104925.migration.sql", "020260808104925")]
	[InlineData("001.phones.settings.json", "001")]
	[InlineData("Migrations/001.sql", "001")]
	public void Version_Part_Keeps_Leading_Zeros(string file, string expectedVersionPart)
	{
		Assert.Equal(expectedVersionPart, MigrationFileNameParser.GetVersionPart(file));
	}

	[Theory]
	[InlineData("001.MIGRATION.sql", nameof(ScriptFileType.Migration))]
	[InlineData("001.BREAKING.sql", nameof(ScriptFileType.Breaking))]
	[InlineData("001.MIGRATION.SETTINGS.json", nameof(ScriptFileType.MigrationSettings))]
	[InlineData("001.BREAKING.SETTINGS.json", nameof(ScriptFileType.BreakingSettings))]
	public void Parses_Upper_Case_Parts_In_Turkish_Culture(string file, string expectedType)
	{
		CultureInfo culture = CultureInfo.CurrentCulture;
		try
		{
			// in tr-TR "I".ToLower() is the dotless "ı": "BREAKING" would become "breakıng", a migration named "BREAKING".
			CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
			Assert.Equal("ı", "I".ToLower(CultureInfo.CurrentCulture));

			ScriptFile result = Parse(file);

			Assert.Null(result.Problem);
			// ScriptFileType is internal: a public test method takes the name of the value.
			Assert.Equal(expectedType, result.Type.ToString());
			Assert.Equal("", result.Name);
		}
		finally
		{
			CultureInfo.CurrentCulture = culture;
		}
	}

	[Fact]
	public void Other_Files_Are_Left_Out()
	{
		Assert.Empty(MigrationFileNameParser.Parse(["readme.md", "001.undo.txt", "notes"]));
	}

	private static ScriptFile Parse(string relativePath) => Assert.Single(MigrationFileNameParser.Parse([relativePath]));
}
