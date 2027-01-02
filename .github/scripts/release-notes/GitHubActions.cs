/// <summary>What a step of a workflow gives to GitHub Actions; nothing in a local run.</summary>
static class GitHubActions
{
	/// <summary>The output "version" of the step, for the next steps.</summary>
	public static void SetVersion(string version) => Append("GITHUB_OUTPUT", $"version={version}\n");

	/// <summary>The text on the page of the run.</summary>
	public static void AddSummary(string markdown) => Append("GITHUB_STEP_SUMMARY", markdown);

	/// <summary>An error is an annotation of the run; in a local run, a line on stderr.</summary>
	public static void WriteError(string error)
		=> Console.Error.WriteLine(Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true" ? $"::error::{error}" : $"error: {error}");

	static void Append(string variable, string text)
	{
		if (Environment.GetEnvironmentVariable(variable) is { Length: > 0 } file)
			File.AppendAllText(file, text);
	}
}
