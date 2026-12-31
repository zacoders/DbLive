using System.Text.RegularExpressions;

/// <summary>
/// The scripts of docs/llms/rename-column.md are copies of scripts of the demo projects, where tests run them.
/// The first line of a copy names its script: <c>-- Migrations/008.migration.sql</c>.
/// </summary>
static partial class DemoCopies
{
	public const string FileName = "rename-column.md";

	/// <summary>The text of the file, with every copy as its script is now.</summary>
	public static string Update(string text) => Copy().Replace(text, copy => Find(copy) is [string script] ? $"{copy.Groups["start"].Value}{Read(script)}\n```" : copy.Value);

	public static IEnumerable<string> Errors(LlmsFile file)
	{
		MatchCollection copies = Copy().Matches(file.Text);
		if (copies.Count == 0)
			yield return $"{file.Path} has no code block that starts with \"-- Migrations/<file>\", so no copy of a demo script is checked.";

		foreach (Match copy in copies)
		{
			List<string> scripts = Find(copy);
			if (scripts.Count != 1)
				yield return $"{file.Path} has a copy of {copy.Groups["path"].Value}, and {scripts.Count} projects of src/Demo have this script instead of one.";
			else if (Read(scripts[0]) != copy.Groups["script"].Value)
				yield return $"{file.Path}: the copy of {scripts[0]} differs from the script. Change the script, then run: dotnet run .github/scripts/llms-docs.cs -- --fix";
		}
	}

	private static List<string> Find(Match copy) => [.. Directory.GetDirectories("src/Demo")
		.Select(project => $"{project.Replace('\\', '/')}/Scripts/{copy.Groups["path"].Value}")
		.Where(File.Exists)];

	/// <summary>The script as the docs show it: spaces for the tabs, no spaces at the end of a line.</summary>
	private static string Read(string script) => string.Join('\n', File.ReadAllText(script).ReplaceLineEndings("\n").Replace("\t", "    ")
		.Split('\n').Select(line => line.TrimEnd())).Trim('\n');

	[GeneratedRegex(@"^(?<start>```\w+\n(--|//) (?<path>Migrations/\S+)\n)(?<script>.*?)\n```$", RegexOptions.Multiline | RegexOptions.Singleline)]
	private static partial Regex Copy();
}
