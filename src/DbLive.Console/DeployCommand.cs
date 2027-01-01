namespace DbLive.Tool;

/// <summary>
/// <c>deploy</c>: one deployment to the database of the connection string, with the log of DbLive on the console.
/// </summary>
internal sealed class DeployCommand(ToolProject project, TextWriter output, TextWriter error)
{
	public async Task<int> RunAsync(DeployParameters parameters)
	{
		DbLiveBuilder builder = project.Provider.AddTo(new DbLiveBuilder())
			.LogTo(output.WriteLine)
			.SetDbConnection(project.ConnectionString)
			.SetScriptsFolder(project.ScriptsPath);

		await using (builder.ConfigureAwait(false))
		{
			try
			{
				await builder.CreateDeployer().DeployAsync(parameters).ConfigureAwait(false);
				return ExitCode.Success;
			}
			catch (Exception ex)
			{
				await error.WriteLineAsync($"The deployment failed. {ErrorText.Of(ex)}").ConfigureAwait(false);

				if (GetHint(ex) is string hint)
				{
					await error.WriteLineAsync(hint).ConfigureAwait(false);
				}

				return ExitCode.Failed;
			}
		}
	}

	/// <summary>
	/// The command for an error that DbLive explains with its C# API, <see cref="DeployParameters"/>, which a user of the tool does not have.
	/// </summary>
	private static string? GetHint(Exception ex) => ex switch
	{
		DatabaseNotFoundException => "With this tool a local or a test database is created by: deploy --create-db",
		CodeNotDeployedException => "With this tool: first deploy, then deploy --breaking, both with the same scripts.",
		MigrationChecksumMismatchException => "With this tool, once you checked that the database matches the files: deploy --repair-checksums",
		_ => null
	};
}
