using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

/// <summary>What release-notes.cs asks git.</summary>
static class Git
{
	/// <summary>
	/// The tag of the previous release: the highest version among the tags that HEAD contains. So a hotfix branch has the
	/// release it starts from, and main has the hotfix once its branch is merged.
	/// </summary>
	public static string PreviousRelease()
		=> Run("tag", "--list", "--merged", "HEAD")
			.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
			.Where(tag => Regex.IsMatch(tag, @"^\d+\.\d+\.\d+$"))
			.MaxBy(tag => Version.Parse(tag))
			?? throw new InvalidOperationException("No tag of a release (<major>.<minor>.<patch>) in the history of HEAD. Fetch the tags and the whole history.");

	/// <summary>The web address of the repository, for the changelog link.</summary>
	public static string RepositoryUrl()
	{
		string? server = Environment.GetEnvironmentVariable("GITHUB_SERVER_URL");
		string? repository = Environment.GetEnvironmentVariable("GITHUB_REPOSITORY");
		if (!string.IsNullOrEmpty(server) && !string.IsNullOrEmpty(repository))
			return $"{server}/{repository}";
		string origin = Run("remote", "get-url", "origin").Trim().TrimEnd('/');
		origin = Regex.Replace(origin, @"^git@([^:]+):", "https://$1/");
		return origin.EndsWith(".git", StringComparison.Ordinal) ? origin[..^4] : origin;
	}

	/// <summary>The output of git; throws when git fails.</summary>
	public static string Run(params string[] args)
	{
		var (exitCode, output, error) = Start(args);
		if (exitCode != 0)
			throw new InvalidOperationException($"git {string.Join(' ', args)} failed: {error.Trim()}");
		return output;
	}

	/// <summary>The output of git; null when git fails: a file that is not in the commit.</summary>
	public static string? RunOrNull(params string[] args)
	{
		var (exitCode, output, _) = Start(args);
		return exitCode == 0 ? output : null;
	}

	static (int ExitCode, string Output, string Error) Start(string[] args)
	{
		var start = new ProcessStartInfo("git")
		{
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			StandardOutputEncoding = Encoding.UTF8,
		};
		foreach (string arg in (string[])["-c", "core.quotepath=off", .. args])
			start.ArgumentList.Add(arg);
		using var process = Process.Start(start)!;
		var error = process.StandardError.ReadToEndAsync();
		string output = process.StandardOutput.ReadToEnd();
		process.WaitForExit();
		return (process.ExitCode, output, error.Result);
	}
}
