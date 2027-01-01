namespace DbLive.Tool;

/// <summary>
/// The tool was called in a wrong way: <see cref="ExitCode.WrongUsage"/>. The message says what to correct, and never has a part of
/// the connection string that can be the password.
/// </summary>
internal sealed class UsageException(string message) : Exception(message);
