/// <summary>Which file of docs/llms/ has which section.</summary>
sealed class SectionMap(LlmsFile main, List<LlmsFile> topics)
{
	private const string Url = "https://zacoders.github.io/DbLive/llms";

	private readonly HashSet<string> _sections = [.. topics.SelectMany(topic => topic.Sections)];

	public int Count => _sections.Count;

	/// <summary>The line for the top of every file of docs/llms/.</summary>
	public string Line => $"{LlmsFile.MapLineStart}, `{Url}/<file>`: {string.Join("; ", topics.Select(topic => $"`{topic.Name}` {string.Join(", ", Listed(topic))}"))}.";

	/// <summary>A section without a heading of its own exists when it has subsections: 8 is 8.1 to 8.6, in three files.</summary>
	public bool Has(string section) => _sections.Contains(section) || _sections.Any(other => other.StartsWith($"{section}.", StringComparison.Ordinal));

	public IEnumerable<string> Errors()
	{
		foreach (IGrouping<string, string> section in topics.SelectMany(topic => topic.Sections, (topic, section) => (topic, section)).GroupBy(item => item.section, item => item.topic.Path))
		{
			if (section.Count() > 1)
				yield return $"Section {section.Key} is there more than once: {string.Join(", ", section)}.";
		}

		foreach (LlmsFile topic in topics)
		{
			List<string> sections = Listed(topic);
			string entry = $"- [{topic.Name}]({Url}/{topic.Name}): Section{(sections.Count > 1 ? "s" : "")} {string.Join(", ", sections)}. ";
			if (!main.Text.Contains($"\n{entry}", StringComparison.Ordinal))
				yield return $"{main.Path} has no line that starts with \"{entry}\".";
		}
	}

	/// <summary>The sections to look for: 5 instead of 5.1 to 5.5 when one file has all of them.</summary>
	private List<string> Listed(LlmsFile topic) => [.. topic.Sections
		.Select(section => section.Split('.')[0] is string whole && IsWhole(topic, whole) ? whole : section)
		.Where(section => section.Contains('.') || IsWhole(topic, section))
		.Distinct()
		.OrderBy(section => int.Parse(section.Split('.')[0]))
		.ThenBy(section => section.Contains('.') ? int.Parse(section.Split('.')[1]) : 0)];

	private bool IsWhole(LlmsFile topic, string section) => topic.Sections.Contains(section)
		&& !topics.Any(other => other != topic && other.Sections.Any(sub => sub.StartsWith($"{section}.", StringComparison.Ordinal)));
}
