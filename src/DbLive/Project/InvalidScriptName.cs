namespace DbLive.Project;

/// <summary>
/// A file with a name that DbLive does not recognize, for <see cref="InvalidScriptNamesException"/>.
/// </summary>
/// <param name="RelativePath">The relative path of the file.</param>
/// <param name="Hint">What is wrong with the name and the right one, a sentence or more.</param>
internal sealed record InvalidScriptName(string RelativePath, string Hint);
