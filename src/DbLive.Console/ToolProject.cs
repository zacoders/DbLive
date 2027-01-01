namespace DbLive.Tool;

/// <summary>
/// What a command works with: the scripts folder and the server.
/// </summary>
/// <param name="ConnectionString">A connection string that the provider reads.</param>
internal sealed record ToolProject(IProvider Provider, string ConnectionString, string ScriptsPath);
