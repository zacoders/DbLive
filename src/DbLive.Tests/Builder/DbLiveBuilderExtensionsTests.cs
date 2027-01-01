using DbLive.MSSQL;
using DbLive.PostgreSQL;
using Microsoft.Extensions.Logging;
using Serilog.Events;

namespace DbLive.Tests.Builder;

public class DbLiveBuilderExtensionsTests
{
	[Fact]
	public async Task SetProject_ReadsScriptsEmbeddedInAssembly()
	{
		using DbLiveBuilder builder = new DbLiveBuilder()
			.SetProject(typeof(DbLiveBuilderExtensionsTests).Assembly);

		IReadOnlyCollection<TestItem> tests = await builder.CreateProject().GetTestsAsync();

		TestItem test = Assert.Single(tests);
		Assert.Equal("Tests/example.sql", test.FileData.RelativePath);
		Assert.Equal("select 'no-error' as assert;", test.FileData.Content);
	}

	[Fact]
	public void SetProject_AssemblyWithoutScripts_Throws()
	{
		using DbLiveBuilder builder = new();

		ScriptsNotEmbeddedException ex = Assert.Throws<ScriptsNotEmbeddedException>(() =>
			builder.SetProject(typeof(DbLiveBuilder).Assembly));

		Assert.Equal("DbLive", ex.AssemblyName);
		Assert.Contains("'DbLive'", ex.Message);
		Assert.Contains("""<PackageReference Include="DbLive" />""", ex.Message);
		Assert.Contains("<DbLiveScriptsFolder>Scripts</DbLiveScriptsFolder>", ex.Message);
	}

	[Theory]
	[InlineData(typeof(MsSqlFixtureBuilder))]
	[InlineData(typeof(PostgreSqlFixtureBuilder))]
	public void SetProject_ProviderAssembly_Throws(Type providerType)
	{
		using DbLiveBuilder builder = new();

		// DbLive's own scripts in the provider assembly are not the project's scripts.
		ScriptsNotEmbeddedException ex = Assert.Throws<ScriptsNotEmbeddedException>(() =>
			builder.SetProject(providerType.Assembly));

		Assert.Equal(providerType.Assembly.GetName().Name, ex.AssemblyName);
	}

	[Fact]
	public async Task SetScriptsFolder_ReadsScriptsFromFolder()
	{
		using TempProject project = new TempProject()
			.AddFile("Migrations/001.migration.sql", "create table dbo.t1 ( id int not null );");

		using DbLiveBuilder builder = new DbLiveBuilder()
			.SetScriptsFolder(project.Path);

		IDbLiveProject dbLiveProject = builder.CreateProject();

		Migration migration = Assert.Single(await dbLiveProject.GetMigrationsAsync());
		Assert.Equal("Migrations/001.migration.sql", migration.Items[MigrationItemType.Migration].FileData.RelativePath);
		Assert.Equal("create table dbo.t1 ( id int not null );", migration.Items[MigrationItemType.Migration].FileData.Content);
	}

	[Fact]
	public async Task SetScriptsFolder_RelativePath_ResolvedAgainstCurrentDirectory()
	{
		using TempProject project = new TempProject()
			.AddFile("Migrations/001.migration.sql", "create table dbo.t1 ( id int not null );");

		using DbLiveBuilder builder = new DbLiveBuilder()
			.SetScriptsFolder(Path.GetRelativePath(Directory.GetCurrentDirectory(), project.Path));

		Assert.Single(await builder.CreateProject().GetMigrationsAsync());
	}

	[Fact]
	public async Task SetScriptsFolder_ReadsTheProjectOncePerBuilder()
	{
		using TempProject project = new TempProject()
			.AddFile("Code/v1.sql", "create view dbo.v1 as select 1 as x;");

		using DbLiveBuilder builder = new DbLiveBuilder()
			.SetScriptsFolder(project.Path);

		Assert.Single(Assert.Single(await builder.CreateProject().GetCodeGroupsAsync()).CodeItems);

		project
			.AddFile("Code/v1.sql", "create view dbo.v1 as select 10 as x;")
			.AddFile("Code/v2.sql", "create view dbo.v2 as select 2 as x;");

		// the same builder: the files as they were at the first read.
		CodeItem item = Assert.Single(Assert.Single(await builder.CreateProject().GetCodeGroupsAsync()).CodeItems);
		Assert.Equal("create view dbo.v1 as select 1 as x;", item.FileData.Content);

		// a new builder for the new build.
		using DbLiveBuilder newBuilder = new DbLiveBuilder()
			.SetScriptsFolder(project.Path);

		Assert.Equal(
			["create view dbo.v1 as select 10 as x;", "create view dbo.v2 as select 2 as x;"],
			Assert.Single(await newBuilder.CreateProject().GetCodeGroupsAsync()).CodeItems.Select(i => i.FileData.Content)
		);
	}

	[Fact]
	public void SetScriptsFolder_MissingFolder_Throws()
	{
		using TempProject project = new();
		using DbLiveBuilder builder = new();

		_ = Assert.Throws<DirectoryNotFoundException>(() => builder.SetScriptsFolder(project.Path));
	}

	[Fact]
	public void LogTo_LogsToTheLogger()
	{
		Serilog.ILogger logger = Substitute.For<Serilog.ILogger>();

		using DbLiveBuilder builder = new DbLiveBuilder()
			.LogTo(logger);

		Assert.Same(logger, builder.GetRequiredService<Serilog.ILogger>());
	}

	[Fact]
	public void LogTo_Null_Throws()
	{
		using DbLiveBuilder builder = new();

		_ = Assert.Throws<ArgumentNullException>(() => builder.LogTo((Serilog.ILogger)null!));
	}

	[Fact]
	public void LogTo_WriteLine_WritesOneLinePerEvent_InTheFormatOfTheXUnitSink()
	{
		List<string> lines = [];
		using DbLiveBuilder builder = new DbLiveBuilder()
			.LogTo(lines.Add);
		Serilog.ILogger logger = builder.GetRequiredService<Serilog.ILogger>();

		logger.Information("Deployed {Count} migrations of {Project}", 2, "MyDb");
		logger.Error(new InvalidOperationException("boom"), "Deployment failed");
		logger.Debug("below Information");

		Assert.Equal(2, lines.Count);
		// the template of Serilog.Sinks.XUnit, which LogToXUnitOutput used before: the lines in the output of a test stay the same.
		Assert.Matches(@"^\[\d\d:\d\d:\d\d INF\] Deployed 2 migrations of MyDb$", lines[0]);
		Assert.Matches(@"^\[\d\d:\d\d:\d\d ERR\] Deployment failed\r?\nSystem.InvalidOperationException: boom$", lines[1]);
	}

	[Fact]
	public void LogTo_NullWriteLine_Throws()
	{
		using DbLiveBuilder builder = new();

		_ = Assert.Throws<ArgumentNullException>(() => builder.LogTo((Action<string>)null!));
	}

	[Theory]
	[InlineData(LogLevel.Trace, "VRB DBG INF WRN ERR FTL")]
	[InlineData(LogLevel.Debug, "DBG INF WRN ERR FTL")]
	[InlineData(LogLevel.Information, "INF WRN ERR FTL")]
	[InlineData(LogLevel.Warning, "WRN ERR FTL")]
	[InlineData(LogLevel.Error, "ERR FTL")]
	[InlineData(LogLevel.Critical, "FTL")]
	[InlineData(LogLevel.None, "")]
	public void LogTo_WriteLine_LogsTheMinimumLevelAndAbove(LogLevel minimumLevel, string expectedLevels)
	{
		List<string> lines = [];
		using DbLiveBuilder builder = new DbLiveBuilder()
			.LogTo(lines.Add, minimumLevel);

		LogOneEventPerLevel(builder.GetRequiredService<Serilog.ILogger>());

		// [12:34:56 INF] message
		Assert.Equal(expectedLevels, string.Join(' ', lines.Select(line => line.Substring(10, 3))));
	}

	[Theory]
	[InlineData(LogLevel.Trace, 6)]
	[InlineData(LogLevel.Debug, 5)]
	[InlineData(LogLevel.Information, 4)]
	[InlineData(LogLevel.Warning, 3)]
	[InlineData(LogLevel.Error, 2)]
	[InlineData(LogLevel.Critical, 1)]
	[InlineData(LogLevel.None, 0)]
	public void LogToConsole_LogsTheMinimumLevelAndAbove(LogLevel minimumLevel, int expectedLevelCount)
	{
		using DbLiveBuilder builder = new DbLiveBuilder()
			.LogToConsole(minimumLevel);
		Serilog.ILogger logger = builder.GetRequiredService<Serilog.ILogger>();

		Assert.Equal(
			Enum.GetValues<LogEventLevel>().Order().TakeLast(expectedLevelCount),
			Enum.GetValues<LogEventLevel>().Order().Where(logger.IsEnabled)
		);
	}

	[Fact]
	public void LogToConsole_WithoutALevel_LogsInformationAndAbove()
	{
		using DbLiveBuilder builder = new DbLiveBuilder()
			.LogToConsole();
		Serilog.ILogger logger = builder.GetRequiredService<Serilog.ILogger>();

		Assert.True(logger.IsEnabled(LogEventLevel.Information));
		Assert.False(logger.IsEnabled(LogEventLevel.Debug));
	}

	[Fact]
	public void LogTo_LoggerFactory_PassesCategoryLevelPropertiesTextAndException()
	{
		using RecordingLoggerProvider provider = new();
		using ILoggerFactory loggerFactory = LoggerFactory.Create(logging => logging.AddProvider(provider));
		using DbLiveBuilder builder = new DbLiveBuilder()
			.LogTo(loggerFactory);
		InvalidOperationException error = new("boom");

		builder.GetRequiredService<Serilog.ILogger>()
			.ForContext(typeof(MigrationsSaver))
			.Error(error, "Deployed {Count} migrations of {Project}, type {ItemType}", 2, "MyDb", MigrationItemType.Breaking);

		LogEntry entry = Assert.Single(provider.Entries);
		Assert.Equal("DbLive.Deployers.Migrations.MigrationsSaver", entry.Category);
		Assert.Equal(LogLevel.Error, entry.Level);
		Assert.Same(error, entry.Exception);
		// the text of LogTo(Action<string>): Serilog writes a string without quotes and an enum with them.
		Assert.Equal("Deployed 2 migrations of MyDb, type \"Breaking\"", entry.Text);
		// AddJsonConsole writes the state with ToString().
		Assert.Equal(entry.Text, entry.State.ToString());
		// the values as they were logged, not values of Serilog.
		Assert.Equal(
			[
				new("Count", 2),
				new("Project", "MyDb"),
				new("ItemType", MigrationItemType.Breaking),
				new("{OriginalFormat}", "Deployed {Count} migrations of {Project}, type {ItemType}")
			],
			Assert.IsAssignableFrom<IReadOnlyList<KeyValuePair<string, object?>>>(entry.State)
		);
	}

	[Fact]
	public void LogTo_LoggerFactory_EventWithoutAClass_HasTheCategoryDbLive()
	{
		using RecordingLoggerProvider provider = new();
		using ILoggerFactory loggerFactory = LoggerFactory.Create(logging => logging.AddProvider(provider));
		using DbLiveBuilder builder = new DbLiveBuilder()
			.LogTo(loggerFactory);

		builder.GetRequiredService<Serilog.ILogger>().Information("Deployed");

		Assert.Equal("DbLive", Assert.Single(provider.Entries).Category);
	}

	[Fact]
	public void LogTo_LoggerFactory_PassesEveryLevel()
	{
		using RecordingLoggerProvider provider = new();
		using ILoggerFactory loggerFactory = LoggerFactory.Create(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(provider));
		using DbLiveBuilder builder = new DbLiveBuilder()
			.LogTo(loggerFactory);

		LogOneEventPerLevel(builder.GetRequiredService<Serilog.ILogger>());

		Assert.Equal(
			[LogLevel.Trace, LogLevel.Debug, LogLevel.Information, LogLevel.Warning, LogLevel.Error, LogLevel.Critical],
			provider.Entries.Select(entry => entry.Level)
		);
	}

	[Fact]
	public void LogTo_LoggerFactory_AppliesTheFiltersOfTheFactory()
	{
		using RecordingLoggerProvider provider = new();
		// Logging:LogLevel of an application: the prefix DbLive, and one class with a level of its own.
		using ILoggerFactory loggerFactory = LoggerFactory.Create(logging => logging
			.AddFilter("DbLive", LogLevel.Error)
			.AddFilter("DbLive.Deployers.Code.CodeDeployer", LogLevel.Debug)
			.AddProvider(provider));
		using DbLiveBuilder builder = new DbLiveBuilder()
			.LogTo(loggerFactory);
		Serilog.ILogger logger = builder.GetRequiredService<Serilog.ILogger>();

		LogOneEventPerLevel(logger.ForContext(typeof(MigrationsSaver)));
		LogOneEventPerLevel(logger.ForContext(typeof(CodeDeployer)));

		Assert.Equal(
			[
				("DbLive.Deployers.Migrations.MigrationsSaver", LogLevel.Error),
				("DbLive.Deployers.Migrations.MigrationsSaver", LogLevel.Critical),
				("DbLive.Deployers.Code.CodeDeployer", LogLevel.Debug),
				("DbLive.Deployers.Code.CodeDeployer", LogLevel.Information),
				("DbLive.Deployers.Code.CodeDeployer", LogLevel.Warning),
				("DbLive.Deployers.Code.CodeDeployer", LogLevel.Error),
				("DbLive.Deployers.Code.CodeDeployer", LogLevel.Critical)
			],
			provider.Entries.Select(entry => (entry.Category, entry.Level))
		);
	}

	[Fact]
	public async Task LogTo_LoggerFactory_IsNotDisposedWithTheBuilder()
	{
		ILoggerFactory loggerFactory = Substitute.For<ILoggerFactory>();

		using (DbLiveBuilder builder = new DbLiveBuilder().LogTo(loggerFactory))
		{
			_ = builder.GetRequiredService<Serilog.ILogger>();
		}

		await using (DbLiveBuilder builder = new DbLiveBuilder().LogTo(loggerFactory))
		{
			_ = builder.GetRequiredService<Serilog.ILogger>();
		}

		loggerFactory.DidNotReceive().Dispose();
	}

	[Fact]
	public void LogTo_NullLoggerFactory_Throws()
	{
		using DbLiveBuilder builder = new();

		ArgumentNullException ex = Assert.Throws<ArgumentNullException>(() => builder.LogTo((ILoggerFactory)null!));

		Assert.Equal("loggerFactory", ex.ParamName);
	}

	[Fact]
	public void SetProject_Null_Throws()
	{
		using DbLiveBuilder builder = new();

		ArgumentNullException ex = Assert.Throws<ArgumentNullException>(() => builder.SetProject(null!));

		Assert.Equal("projectAssembly", ex.ParamName);
	}

	[Fact]
	public void SetScriptsFolder_Null_Throws()
	{
		using DbLiveBuilder builder = new();

		ArgumentNullException ex = Assert.Throws<ArgumentNullException>(() => builder.SetScriptsFolder(null!));

		Assert.Equal("scriptsPath", ex.ParamName);
	}

	[Fact]
	public void SetDbConnection_Null_Throws()
	{
		using DbLiveBuilder builder = new();

		ArgumentNullException ex = Assert.Throws<ArgumentNullException>(() => builder.SetDbConnection(null!));

		Assert.Equal("sqlDbConnectionString", ex.ParamName);
	}

	private static void LogOneEventPerLevel(Serilog.ILogger logger)
	{
		foreach (LogEventLevel level in Enum.GetValues<LogEventLevel>().Order())
		{
			logger.Write(level, "message");
		}
	}

	private sealed record LogEntry(string Category, LogLevel Level, object State, Exception? Exception, string Text);

	/// <summary>
	/// A provider of Microsoft.Extensions.Logging that keeps what a real one, such as the console, gets.
	/// </summary>
	private sealed class RecordingLoggerProvider : ILoggerProvider
	{
		public List<LogEntry> Entries { get; } = [];

		public ILogger CreateLogger(string categoryName) => new RecordingLogger(categoryName, Entries);

		public void Dispose()
		{
		}

		private sealed class RecordingLogger(string category, List<LogEntry> entries) : ILogger
		{
			public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

			public bool IsEnabled(LogLevel logLevel) => true;

			public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
				=> entries.Add(new LogEntry(category, logLevel, state!, exception, formatter(state, exception)));
		}
	}
}
