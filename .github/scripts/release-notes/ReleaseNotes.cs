using System.Text;

/// <summary>The parts of the release notes, in Markdown.</summary>
static class ReleaseNotes
{
	static readonly (string Heading, Func<ClosedTask, bool> Match)[] Groups =
	[
		("Breaking changes", t => t.Breaking),
		("Features", t => !t.Breaking && t.Type == "feature"),
		("Fixes", t => !t.Breaking && t.Type == "bug"),
		("Other", t => !t.Breaking && t.Type is not ("feature" or "bug")),
	];

	/// <summary>The version of the next release, and the errors.</summary>
	public static string Summary(string previous, string version, VersionBump bump, List<string> errors)
	{
		var text = new StringBuilder();
		text.AppendLine($"The next release is **{version}**: {previous} + {bump.Name} ({bump.Why}).").AppendLine();
		if (errors.Count > 0)
		{
			text.AppendLine("**Errors:**").AppendLine();
			foreach (string error in errors)
				text.AppendLine($"- {error}");
			text.AppendLine();
		}
		text.AppendLine("---").AppendLine();
		return text.ToString();
	}

	/// <summary>The notes of the tasks under the headings of <see cref="Groups"/>, each with a link to its task file.</summary>
	public static string Changes(List<ClosedTask> tasks, string previous, string version)
	{
		var listed = tasks.Where(t => t.IsListed).ToList();
		var text = new StringBuilder();
		foreach (var (heading, match) in Groups)
		{
			var items = listed.Where(match).ToList();
			if (items.Count == 0)
				continue;
			text.AppendLine($"## {heading}").AppendLine();
			foreach (var task in items)
				text.Append(Item(task.Note!, task.Link(version)));
			text.AppendLine();
		}
		if (listed.Count == 0)
			text.AppendLine($"No change for the users of the packages since {previous}.").AppendLine();
		return text.ToString();
	}

	public static string ChangelogLink(string previous, string version)
		=> $"**Full changelog:** {Git.RepositoryUrl()}/compare/{previous}...{version}{Environment.NewLine}";

	// A list item: the first paragraph ends with the link to the task, the other lines are indented into the item.
	static string Item(string note, string link)
	{
		var lines = note.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
		int blank = lines.FindIndex(l => l.Trim().Length == 0);
		lines[(blank < 0 ? lines.Count : blank) - 1] += $" ({link})";
		var item = new StringBuilder();
		for (int i = 0; i < lines.Count; i++)
			item.AppendLine(i == 0 ? $"- {lines[i]}" : lines[i].Length == 0 ? "" : $"  {lines[i]}");
		return item.ToString();
	}
}
