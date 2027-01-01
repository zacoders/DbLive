using System.Reflection;

namespace DbLive.Tests.Testing;

public class DbLiveSqlTestsTests
{
	[Fact]
	public void Get_WithoutProjectDirMetadata_ReadsTheTests_WithoutSourceFile()
	{
		// this assembly is a SQL project without the ProjectDir metadata.
		SqlTestInfo test = Assert.Single(DbLiveSqlTests.Get(typeof(DbLiveSqlTestsTests).Assembly));

		Assert.Equal("Tests/example.sql", test.RelativePath);
		Assert.Null(test.SourceFilePath);
		Assert.Equal("Tests/example.sql", test.ToString());
	}

	[Fact]
	public void Get_WithProjectDirMetadata_SourceFileIsTheScriptInTheSourceProject()
	{
		Assembly project = Assembly.Load("DemoMSSQLEmpty");

		SqlTestInfo test = Assert.Single(DbLiveSqlTests.Get(project));

		Assert.Equal("Tests/no_user_tables.sql", test.RelativePath);
		string expectedPath = Path.Combine(DbLiveSqlTests.GetSourceScriptsPath(project)!, "Tests", "no_user_tables.sql");
		Assert.Equal(Path.GetFullPath(expectedPath), test.SourceFilePath);
		Assert.True(File.Exists(test.SourceFilePath));
	}

	[Fact]
	public void Get_TestsOfTheTestsFolder_ThenOfTheCodeFolder_ThenOfTheMigrations_EachSortedByRelativePath()
	{
		string[] paths = [.. DbLiveSqlTests.Get(Assembly.Load("DemoMSSQL")).Select(test => test.RelativePath)];

		string[] testsFolder = [.. paths.Where(path => path.StartsWith("Tests/", StringComparison.Ordinal))];
		string[] codeFolder = [.. paths.Where(path => path.StartsWith("Code/", StringComparison.Ordinal))];
		string[] migrations = [.. paths.Where(path => path.StartsWith("Migrations/", StringComparison.Ordinal))];
		Assert.NotEmpty(testsFolder);
		Assert.NotEmpty(codeFolder);
		Assert.NotEmpty(migrations);
		Assert.Equal(
			[
				.. testsFolder.Order(StringComparer.OrdinalIgnoreCase),
				.. codeFolder.Order(StringComparer.OrdinalIgnoreCase),
				.. migrations.Order(StringComparer.OrdinalIgnoreCase)
			],
			paths
		);
		Assert.DoesNotContain(paths, path => path.EndsWith("setup.test.sql", StringComparison.OrdinalIgnoreCase));
	}

	[Fact]
	public void Get_ProjectError_Throws()
	{
		// not caught: a test framework fails the discovery with it, instead of a run with no SQL tests.
		ScriptsNotEmbeddedException ex = Assert.Throws<ScriptsNotEmbeddedException>(
			() => DbLiveSqlTests.Get(typeof(DbLiveBuilder).Assembly)
		);

		Assert.Equal("DbLive", ex.AssemblyName);
	}

	[Fact]
	public void Get_Null_Throws()
	{
		_ = Assert.Throws<ArgumentNullException>(() => DbLiveSqlTests.Get(null!));
	}

	[Fact]
	public void GetSourceScriptsPath_FromProjectDirMetadata()
	{
		string? sourcePath = DbLiveSqlTests.GetSourceScriptsPath(Assembly.Load("DemoMSSQLEmpty"));

		Assert.NotNull(sourcePath);
		Assert.EndsWith(Path.Combine("DemoMSSQLEmpty", "Scripts"), sourcePath);
		Assert.True(Directory.Exists(sourcePath));
	}

	[Fact]
	public void GetSourceScriptsPath_WithoutProjectDirMetadata_Null()
	{
		Assert.Null(DbLiveSqlTests.GetSourceScriptsPath(typeof(DbLiveSqlTestsTests).Assembly));
	}

	[Theory]
	[InlineData(null, "Scripts")]
	[InlineData("", "Scripts")]
	[InlineData("Db", "Db")]
	[InlineData(@"Db\Sql", "Db/Sql")]
	[InlineData("Db/Sql", "Db/Sql")]
	public void GetSourceScriptsPath_FromDbLiveScriptsFolderMetadata(string? scriptsFolder, string expectedFolder)
	{
		string projectDir = Path.Combine(Path.GetTempPath(), "MyDb") + Path.DirectorySeparatorChar;

		string? sourcePath = DbLiveSqlTests.GetSourceScriptsPath(projectDir, scriptsFolder);

		Assert.Equal(Path.Combine(projectDir, expectedFolder.Replace('/', Path.DirectorySeparatorChar)), sourcePath);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	public void GetSourceScriptsPath_WithoutProjectDir_Null(string? projectDir)
	{
		Assert.Null(DbLiveSqlTests.GetSourceScriptsPath(projectDir, "Db"));
	}
}
