using System.Text;
using System.Text.RegularExpressions;

/// <summary>A file of the reference for AI agents: docs/llms.txt or a file of docs/llms/.</summary>
sealed partial class LlmsFile
{
	/// <summary>The line at the top of every file of docs/llms/ that says which file has which section.</summary>
	public const string MapLineStart = "> Sections by file";

	public required string Path { get; init; }

	/// <summary>The text with LF line endings: a Windows checkout has CRLF.</summary>
	public required string Text { get; set; }

	public string Name => System.IO.Path.GetFileName(Path);

	/// <summary>The numbers of the headings, in the order of the file: <c>5</c>, <c>5.1</c>.</summary>
	public List<string> Sections => [.. Heading().Matches(WithoutCode()).Select(match => match.Groups["number"].Value)];

	/// <summary>The numbers of the hard rules: the lines <c>5. **...</c> of docs/llms.txt.</summary>
	public HashSet<int> Rules => [.. Rule().Matches(Text).Select(match => int.Parse(match.Groups["number"].Value))];

	public string? MapLine => Text.Split('\n').FirstOrDefault(line => line.StartsWith(MapLineStart, StringComparison.Ordinal));

	public static LlmsFile Read(string path) => new() { Path = path.Replace('\\', '/'), Text = File.ReadAllText(path).ReplaceLineEndings("\n") };

	/// <summary>The sections that the text refers to: <c>Section 5.2</c>, <c>Sections 4 and 5.1</c>, <c>Sections 8.2, 11.6</c>.</summary>
	public IEnumerable<string> References() => SectionReference().Matches(Text)
		.SelectMany(match => match.Groups["number"].Captures.Select(capture => capture.Value)).Distinct();

	/// <summary>The hard rules that the text refers to: <c>rule 14</c>, <c>rules 1 and 2</c>.</summary>
	public IEnumerable<int> RuleReferences() => RuleReference().Matches(Text)
		.SelectMany(match => match.Groups["number"].Captures.Select(capture => int.Parse(capture.Value))).Distinct();

	public void WriteMapLine(string line)
	{
		if (MapLine is string old)
			Write(Text.Replace(old, line));
	}

	/// <summary>Writes the file when the text is a new one, with the line endings it has.</summary>
	public void Write(string text)
	{
		if (text == Text)
			return;
		Text = text;
		string lineEnding = File.ReadAllText(Path).Contains("\r\n") ? "\r\n" : "\n";
		File.WriteAllText(Path, Text.ReplaceLineEndings(lineEnding), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
	}

	/// <summary>A comment of a code block can look like a heading.</summary>
	private string WithoutCode() => CodeBlock().Replace(Text, "");

	[GeneratedRegex(@"^#{2,3} (?<number>\d+(\.\d+)?)\.? ", RegexOptions.Multiline)]
	private static partial Regex Heading();

	[GeneratedRegex(@"^(?<number>\d+)\. \*\*", RegexOptions.Multiline)]
	private static partial Regex Rule();

	[GeneratedRegex(@"\b[Ss]ections? (?<number>\d+(\.\d+)?)((, and |, | and | to )(?<number>\d+(\.\d+)?))*")]
	private static partial Regex SectionReference();

	[GeneratedRegex(@"\brules? (?<number>\d+)((, | and )(?<number>\d+))*")]
	private static partial Regex RuleReference();

	[GeneratedRegex(@"^ *```.*?^ *```", RegexOptions.Multiline | RegexOptions.Singleline)]
	private static partial Regex CodeBlock();
}
