namespace DbLive.Tool;

/// <summary>
/// The exit codes of the tool, a part of its public interface (docs/versioning.md).
/// </summary>
internal static class ExitCode
{
	public const int Success = 0;

	/// <summary>The deployment or a test failed.</summary>
	public const int Failed = 1;

	/// <summary>The tool was called in a wrong way, so it did nothing: the arguments, the connection string, the scripts folder.</summary>
	public const int WrongUsage = 2;
}
