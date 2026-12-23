using Serilog.Core;
using Serilog.Events;
using System.Reflection;
using ILoggerFactory = Microsoft.Extensions.Logging.ILoggerFactory;
using LogLevel = Microsoft.Extensions.Logging.LogLevel;

namespace DbLive;

/// <summary>
/// Configures a <see cref="DbLiveBuilder"/>: the connection, the project, the logger. The provider comes from its package:
/// <c>.SqlServer()</c> in <c>DbLive.MSSQL</c>, <c>.PostgreSQL()</c> in <c>DbLive.PostgreSQL</c>.
/// </summary>
[ExcludeFromCodeCoverage]
public static class DbLiveBuilderExtensions
{
	/// <summary>
	/// Logs to the console, with a Serilog console logger. Logs events of level Information and above.
	/// </summary>
	/// <param name="builder">The builder instance to configure.</param>
	/// <returns>The same builder instance for chaining.</returns>
	public static DbLiveBuilder LogToConsole(this DbLiveBuilder builder)
		=> builder.LogToConsole(LogLevel.Information);

	/// <summary>
	/// Logs to the console, with a Serilog console logger. Logs events of level <paramref name="minimumLevel"/> and above.
	/// </summary>
	/// <param name="builder">The builder instance to configure.</param>
	/// <param name="minimumLevel">The lowest level to log. <see cref="LogLevel.Debug"/> also shows the error of a code file that
	/// fails and is retried; <see cref="LogLevel.None"/> logs nothing.</param>
	/// <returns>The same builder instance for chaining.</returns>
	public static DbLiveBuilder LogToConsole(this DbLiveBuilder builder, LogLevel minimumLevel)
	{
		return builder.ConfigureServices(services =>
		{
			Logger logger = new LoggerConfiguration()
				.MinimumLevel.Is(ToSerilogLevel(minimumLevel))
				.WriteTo.Console()
				.CreateLogger();

			_ = services.AddSingleton<ILogger>(logger);
		});
	}

	/// <summary>
	/// Logs to <paramref name="logger"/>, any Serilog logger.
	/// </summary>
	/// <param name="builder">The builder instance to configure.</param>
	/// <param name="logger">The logger. The builder does not dispose it.</param>
	/// <returns>The same builder instance for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="logger"/> is null.</exception>
	public static DbLiveBuilder LogTo(this DbLiveBuilder builder, ILogger logger)
	{
		ArgumentNullException.ThrowIfNull(logger);

		return builder.ConfigureServices(services =>
		{
			_ = services.AddSingleton(logger);
		});
	}

	/// <summary>
	/// Logs to <paramref name="loggerFactory"/>, the logging of the application (<c>Microsoft.Extensions.Logging</c>). Its log level
	/// filters decide what is logged. The category is the full name of the class that logs, so <c>DbLive</c> in <c>Logging:LogLevel</c>
	/// sets the level of the whole log of DbLive.
	/// </summary>
	/// <param name="builder">The builder instance to configure.</param>
	/// <param name="loggerFactory">The factory, for example <c>host.Services.GetRequiredService&lt;ILoggerFactory&gt;()</c>.
	/// The builder does not dispose it.</param>
	/// <returns>The same builder instance for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="loggerFactory"/> is null.</exception>
	public static DbLiveBuilder LogTo(this DbLiveBuilder builder, ILoggerFactory loggerFactory)
	{
		ArgumentNullException.ThrowIfNull(loggerFactory);

		return builder.ConfigureServices(services =>
		{
			// every event reaches the sink: only the filters of the application apply.
			Logger logger = new LoggerConfiguration()
				.MinimumLevel.Verbose()
				.WriteTo.Sink(new LoggerFactorySink(loggerFactory))
				.CreateLogger();

			_ = services.AddSingleton<ILogger>(logger);
		});
	}

	/// <summary>
	/// Logs to <paramref name="writeLine"/>, one line per event: <c>[12:34:56 INF] message</c>, the exception on the next lines.
	/// For the output of a test in any test framework: <c>LogTo(TestContext.WriteLine)</c>, <c>LogTo(output.WriteLine)</c>.
	/// Logs events of level <paramref name="minimumLevel"/> and above.
	/// </summary>
	/// <param name="builder">The builder instance to configure.</param>
	/// <param name="writeLine">Gets each line. Called one line at a time, also while SQL tests run in parallel.</param>
	/// <param name="minimumLevel">The lowest level to log, Information by default. <see cref="LogLevel.Debug"/> also shows the error of
	/// a code file that fails and is retried; <see cref="LogLevel.None"/> logs nothing.</param>
	/// <returns>The same builder instance for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="writeLine"/> is null.</exception>
	public static DbLiveBuilder LogTo(this DbLiveBuilder builder, Action<string> writeLine, LogLevel minimumLevel = LogLevel.Information)
	{
		ArgumentNullException.ThrowIfNull(writeLine);

		return builder.ConfigureServices(services =>
		{
			Logger logger = new LoggerConfiguration()
				.MinimumLevel.Is(ToSerilogLevel(minimumLevel))
				.WriteTo.Sink(new WriteLineSink(writeLine))
				.CreateLogger();

			_ = services.AddSingleton<ILogger>(logger);
		});
	}

	// the levels have the same numbers in both libraries: Trace and Verbose are 0, Critical and Fatal are 5.
	// None is 6, above every level of Serilog, so nothing is logged.
	private static LogEventLevel ToSerilogLevel(LogLevel level) => (LogEventLevel)level;

	/// <summary>
	/// The database to deploy to and to run the SQL tests against.
	/// </summary>
	/// <param name="builder">The builder instance to configure.</param>
	/// <param name="sqlDbConnectionString">The connection string of the database. A deployment creates the database only with
	/// <see cref="DeployParameters.CreateDbIfNotExists"/>.</param>
	/// <returns>The same builder instance for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="sqlDbConnectionString"/> is null.</exception>
	public static DbLiveBuilder SetDbConnection(this DbLiveBuilder builder, string sqlDbConnectionString)
	{
		ArgumentNullException.ThrowIfNull(sqlDbConnectionString);

		return builder.ConfigureServices(services =>
		{
			_ = services.AddSingleton<IDbLiveDbConnection>(new DbLiveDbConnection(sqlDbConnectionString));
		});
	}

	/// <summary>
	/// Reads the scripts embedded in the SQL project assembly: resources named <c>DbLive/&lt;path relative to Scripts&gt;</c>.
	/// </summary>
	/// <param name="builder">The builder instance to configure.</param>
	/// <param name="projectAssembly">The assembly of the SQL Project.</param>
	/// <returns>The same builder instance for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="projectAssembly"/> is null.</exception>
	/// <exception cref="ScriptsNotEmbeddedException">The assembly has no embedded scripts.</exception>
	public static DbLiveBuilder SetProject(this DbLiveBuilder builder, Assembly projectAssembly)
	{
		ArgumentNullException.ThrowIfNull(projectAssembly);

		AssemblyScriptSource scriptSource = new(projectAssembly, AssemblyScriptSource.ProjectPrefix);

		// otherwise a forgotten EmbeddedResource item deploys an empty project.
		if (scriptSource.GetFiles().Count == 0)
		{
			throw new ScriptsNotEmbeddedException(projectAssembly.GetName().Name ?? projectAssembly.FullName ?? "");
		}

		return builder.ConfigureServices(services =>
		{
			_ = services.AddSingleton<IScriptSource>(scriptSource);
		});
	}

	/// <summary>
	/// Reads the scripts from a folder.
	/// </summary>
	/// <param name="builder">The builder instance to configure.</param>
	/// <param name="scriptsPath">The scripts folder. A relative path is resolved against the current directory.</param>
	/// <returns>The same builder instance for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="scriptsPath"/> is null.</exception>
	/// <exception cref="DirectoryNotFoundException">The folder does not exist.</exception>
	public static DbLiveBuilder SetScriptsFolder(this DbLiveBuilder builder, string scriptsPath)
	{
		ArgumentNullException.ThrowIfNull(scriptsPath);

		string fullPath = Path.GetFullPath(scriptsPath);

		if (!Directory.Exists(fullPath))
		{
			throw new DirectoryNotFoundException($"Scripts folder '{fullPath}' not found.");
		}

		FolderScriptSource scriptSource = new(fullPath);

		return builder.ConfigureServices(services =>
		{
			_ = services.AddSingleton<IScriptSource>(scriptSource);
		});
	}
}

