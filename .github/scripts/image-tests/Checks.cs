/// <summary>
/// The checks of one provider. They are printed at the end, because the providers are checked at the same time.
/// </summary>
sealed class Checks(string name)
{
	readonly List<string> lines = [];

	public bool Failed { get; private set; }

	/// <summary>The run ended with this exit code, and its output has all these texts, no password and no message of .NET that a native
	/// library is not in the image.</summary>
	public void Expect(string check, int exitCode, CommandResult run, params string[] texts)
	{
		string[] missing = [.. texts.Where(text => !run.Output.Contains(text, StringComparison.Ordinal))];
		if (run.ExitCode != exitCode)
			Fail(check, $"exit code {run.ExitCode}, expected {exitCode}.", run.Output);
		else if (missing.Length > 0)
			Fail(check, $"the output does not have '{string.Join("', '", missing)}'.", run.Output);
		else if (run.Output.Contains("Secret", StringComparison.Ordinal))
			Fail(check, "the output has a password.", run.Output);
		else if (run.Output.Contains("Cannot load library", StringComparison.Ordinal))
			Fail(check, "the image has no library that .NET looks for.", run.Output);
		else
			lines.Add($"   ok: {check}, exit code {exitCode}");
	}

	public void ExpectDatabases(string check, string[] expected, string[] actual)
	{
		if (!actual.SequenceEqual(expected))
			Fail(check, $"databases [{string.Join(", ", actual)}], expected [{string.Join(", ", expected)}].", "");
		else
			lines.Add($"   ok: {check}");
	}

	public void Print()
	{
		Console.WriteLine();
		Console.WriteLine($"== {name}");
		foreach (string line in lines)
			Console.WriteLine(line);
	}

	void Fail(string check, string reason, string output)
	{
		Failed = true;
		lines.Add($"   FAIL: {check}: {reason}{Environment.NewLine}{output}");
	}
}
