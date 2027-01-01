using System.CommandLine;
using System.CommandLine.Help;

namespace DbLive.Tool;

/// <summary>
/// The commands <c>deploy</c> and <c>test</c>: reads the arguments, checks what the tool was given, and runs the command.
/// </summary>
/// <param name="scriptsPath">The scripts folder of the project.</param>
/// <param name="connectionString">The value of <see cref="ConnectionVariable"/>, null when it is not set.</param>
/// <param name="output">Gets the log of a deployment and the results of the tests.</param>
/// <param name="error">Gets why the tool failed.</param>
internal sealed class CommandLineTool(string scriptsPath, string? connectionString, TextWriter output, TextWriter error)
{
	/// <summary>
	/// Not an argument: the connection string has the password, and arguments are visible in the list of processes and in the log of a
	/// pipeline.
	/// </summary>
	public const string ConnectionVariable = "DBLIVE_CONNECTION";

	private static readonly IProvider[] Providers = [new PostgreSqlProvider(), new MsSqlProvider()];

	public async Task<int> RunAsync(string[] args)
	{
		// no response files: an argument that starts with @ is an argument.
		ParseResult arguments = CreateCommand().Parse(args, new ParserConfiguration { ResponseFileTokenReplacer = null });

		if (arguments.Errors.Count > 0)
		{
			foreach (string message in arguments.Errors.Select(parseError => parseError.Message))
			{
				await error.WriteLineAsync(message).ConfigureAwait(false);
			}

			await error.WriteLineAsync("Run it with --help to see the commands and their options.").ConfigureAwait(false);
			return ExitCode.WrongUsage;
		}

		try
		{
			return await arguments.InvokeAsync(new InvocationConfiguration
			{
				Output = output,
				Error = error,
				EnableDefaultExceptionHandler = false,
				// SIGTERM and Ctrl+C end the process, as they end a deployer in C#: the server rolls back the open transaction.
				ProcessTerminationTimeout = null
			}).ConfigureAwait(false);
		}
		catch (UsageException ex)
		{
			await error.WriteLineAsync(ex.Message).ConfigureAwait(false);
			return ExitCode.WrongUsage;
		}
	}

	private Command CreateCommand()
	{
		Option<string> provider = new("--provider")
		{
			Description = "The database engine",
			Required = true
		};
		_ = provider.AcceptOnlyFromAmong([.. Providers.Select(p => p.Name)]);

		return new Command("dblive", $"Deploys and tests a database with DbLive. Reads the scripts from {scriptsPath}, and the connection string from the environment variable {ConnectionVariable}.")
		{
			CreateDeployCommand(provider),
			CreateTestCommand(provider),
			new HelpOption(),
			new VersionOption()
		};
	}

	private Command CreateDeployCommand(Option<string> provider)
	{
		Option<bool> breaking = new("--breaking")
		{
			Description = "Deploy the breaking phase of the release, once the previous version of the application is gone"
		};
		Option<bool> createDb = new("--create-db")
		{
			Description = "Create the database if it does not exist. For a local or a test database, not for production"
		};
		Option<bool> repairChecksums = new("--repair-checksums")
		{
			Description = "Accept the applied migrations as they are in the project now. For one deployment, after you checked that the database matches them"
		};

		Command command = new("deploy", "Deploys the release: the migrations and the code. Runs no tests")
		{
			provider, breaking, createDb, repairChecksums
		};

		command.Validators.Add(result =>
		{
			if (!result.GetValue(breaking)) return;

			foreach (Option<bool> option in new[] { createDb, repairChecksums }.Where(result.GetValue))
			{
				result.AddError($"{option.Name} belongs to the deployment of the release: it does not go together with {breaking.Name}.");
			}
		});

		command.SetAction((arguments, _) =>
		{
			ToolProject project = GetProject(arguments.GetRequiredValue(provider));

			// not in GetProject: test replaces the name, so it needs none.
			project.Provider.CheckDatabaseName(project.ConnectionString);

			DeployParameters parameters = arguments.GetValue(breaking)
				? DeployParameters.Breaking
				: DeployParameters.Default with
				{
					CreateDbIfNotExists = arguments.GetValue(createDb),
					RepairMigrationChecksums = arguments.GetValue(repairChecksums)
				};

			return new DeployCommand(project, output, error).RunAsync(parameters);
		});

		return command;
	}

	private Command CreateTestCommand(Option<string> provider)
	{
		Command command = new("test", "Runs the SQL tests and the deployment test in new databases on the server of the connection string, and drops them. The database that the string names is not touched")
		{
			provider
		};

		command.SetAction((arguments, _) => new TestCommand(GetProject(arguments.GetRequiredValue(provider)), output).RunAsync());

		return command;
	}

	/// <exception cref="UsageException">No connection string or one that is not valid, no scripts.</exception>
	private ToolProject GetProject(string providerName)
	{
		// a secret written by a shell or read from a file often ends with a line break.
		string connection = connectionString?.Trim() ?? "";

		if (connection.Length == 0)
		{
			throw new UsageException($"The environment variable {ConnectionVariable} is not set. It is the connection string of the database.");
		}

		IProvider provider = Providers.Single(p => p.Name == providerName);

		string validConnection = provider.ReadConnectionString(connection);

		// Docker creates an empty folder for a mount from a path that does not exist: without the check a typo in the path is a deployment
		// of nothing and a test run without tests, both successful. SetProject has the same check for an assembly.
		if (!HasScripts())
		{
			throw new UsageException(
				$"No scripts in {scriptsPath}. Mount the scripts folder of the project (docker run -v ./db:{scriptsPath}:ro ...) and check its path, "
				+ $"or copy it in the Dockerfile of an image of your own (COPY db/ {scriptsPath})."
			);
		}

		return new ToolProject(provider, validConnection, scriptsPath);
	}

	/// <exception cref="UsageException">A folder that the tool may not read. All of them are read, not only up to the first file.</exception>
	private bool HasScripts()
	{
		try
		{
			return Directory.Exists(scriptsPath) && Directory.GetFiles(scriptsPath, "*", SearchOption.AllDirectories).Length > 0;
		}
		catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
		{
			throw new UsageException(
				$"The scripts in {scriptsPath} cannot be read: {ex.Message} The user of the container has no root permissions. "
				+ "Let other users read the folder (chmod -R o+rX ./db), or run the container as its owner (docker run --user \"$(id -u)\" ...)."
			);
		}
	}
}
