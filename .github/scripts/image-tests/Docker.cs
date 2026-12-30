using System.Diagnostics;

/// <summary>A finished command: its exit code, and its output with the error output after it.</summary>
sealed record CommandResult(string Command, int ExitCode, string Output)
{
	public CommandResult ThrowIfFailed() => ExitCode == 0
		? this
		: throw new InvalidOperationException($"{Command} failed (exit code {ExitCode}):{Environment.NewLine}{Output}");
}

static class Docker
{
	public static CommandResult Run(params string[] arguments) => Run(environment: [], arguments);

	/// <param name="environment">For the docker process: <c>docker run -e NAME</c> passes the value of NAME on, so a connection string
	/// is not in the arguments, and not in the message of a failure.</param>
	public static CommandResult Run(Dictionary<string, string> environment, params string[] arguments)
	{
		var info = new ProcessStartInfo("docker") { RedirectStandardOutput = true, RedirectStandardError = true };
		foreach (string argument in arguments)
			info.ArgumentList.Add(argument);
		foreach (var (name, value) in environment)
			info.Environment[name] = value;

		using var process = Process.Start(info)!;
		Task<string> error = process.StandardError.ReadToEndAsync();
		string output = process.StandardOutput.ReadToEnd();
		process.WaitForExit();
		return new CommandResult($"docker {string.Join(' ', arguments)}", process.ExitCode, output + error.Result);
	}
}
