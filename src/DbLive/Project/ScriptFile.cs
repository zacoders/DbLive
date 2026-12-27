namespace DbLive.Project;

/// <summary>
/// A file of a project folder, by its name alone, without its content.
/// </summary>
[ExcludeFromCodeCoverage]
internal sealed record ScriptFile
{
	public required ScriptFolder Folder { get; init; }

	public required string RelativePath { get; init; }

	/// <summary>
	/// The type of the file. With a <see cref="Problem"/>, the type that the file most likely has under its right name.
	/// </summary>
	public required ScriptFileType Type { get; init; }

	/// <summary>
	/// The version of a file of the Migrations folder, 0 in the other folders.
	/// </summary>
	public long Version { get; init; }

	/// <summary>
	/// The name between the version and the type, of a file of the Migrations folder: <c>phones</c> of <c>007.phones.breaking.sql</c>.
	/// Empty when the file has none.
	/// </summary>
	public string Name { get; init; } = "";

	/// <summary>
	/// What is wrong with the name of the file and its right name, a sentence or more. Null when the name is valid.
	/// </summary>
	public string? Problem { get; init; }

	/// <summary>
	/// The right file name of a file with a <see cref="Problem"/>, in the same folder. Null when only its author can tell: the name
	/// has nothing but a type, or the file belongs to another folder.
	/// </summary>
	public string? NewFileName { get; init; }

	/// <summary>
	/// The name of the file once the wrong names of the project are corrected.
	/// </summary>
	public string RightFileName => NewFileName ?? Path.GetFileName(RelativePath);
}
