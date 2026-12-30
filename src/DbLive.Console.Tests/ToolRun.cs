namespace DbLive.Tool.Tests;

/// <summary>
/// One run of the tool in the process of the test: the exit code and what it wrote.
/// </summary>
/// <param name="Error">What went to the error output.</param>
internal sealed record ToolRun(int ExitCode, string Output, string Error)
{
	public string All => Output + Error;

	public string[] Lines => Output.ReplaceLineEndings("\n").Split('\n');

	public static async Task<ToolRun> RunAsync(string scriptsPath, string? connectionString, params string[] args)
	{
		using StringWriter output = new();
		using StringWriter error = new();

		int exitCode = await new CommandLineTool(scriptsPath, connectionString, output, error).RunAsync(args).ConfigureAwait(false);

		ToolRun run = new(exitCode, output.ToString(), error.ToString());
		TestContext.Current.TestOutputHelper?.WriteLine($"> {string.Join(' ', args)}{Environment.NewLine}{run.All}{Environment.NewLine}exit code {exitCode}");
		return run;
	}
}
