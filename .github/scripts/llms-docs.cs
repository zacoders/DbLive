#!/usr/bin/env dotnet
// Checks the reference for AI agents, docs/llms.txt and docs/llms/*.md ("Documentation" in Development.md).
//
//   dotnet run .github/scripts/llms-docs.cs            checks, exit code 1 when something is wrong
//   dotnet run .github/scripts/llms-docs.cs -- --fix   writes the line "Sections by file" and the copies of the demo scripts first
//
// An agent gets only the beginning of a long file, and finds "Section 5.2" by the list of the files. So the script checks:
// - no file is longer than MaxLength;
// - a section is in one file only, and every "Section N" and "rule N" of the text exists;
// - llms.txt lists every file of docs/llms/ with the sections it has;
// - every file of docs/llms/ says at its top which section is in which file;
// - the scripts of rename-column.md are the same as in the demo projects, where tests run them.
//
// This file is the outline. The steps are in llms-docs/: LlmsFile.cs (a file, its sections and what it refers to),
// SectionMap.cs (which file has which section) and DemoCopies.cs (the copies of the demo scripts).

#:include llms-docs/LlmsFile.cs
#:include llms-docs/SectionMap.cs
#:include llms-docs/DemoCopies.cs

// The lowest limit of the ways an agent reads a file. The shell tool of Claude Code showed the first 2 KB of an output of
// 30 100 characters (tasks/1006-shorten-sql-tests-reference.md); WebFetch returned the first 39 943 characters of a longer
// file as they are, and a summary of the rest (tasks/done/1004-llms-full-core-and-reference.md). In characters, with LF line
// endings, as the files are published.
const int MaxLength = 30_000;

// the root of the repository: the script may be run from any folder of it.
string? root = Environment.CurrentDirectory;
while (root is not null && !Directory.Exists(Path.Combine(root, ".github")))
	root = Path.GetDirectoryName(root);
Environment.CurrentDirectory = root ?? throw new InvalidOperationException("Run the script inside the DbLive repository.");

LlmsFile main = LlmsFile.Read("docs/llms.txt");
List<LlmsFile> topics = [.. Directory.GetFiles("docs/llms", "*.md").Order(StringComparer.Ordinal).Select(LlmsFile.Read)];
SectionMap map = new(main, topics);
LlmsFile recipe = topics.Single(topic => topic.Name == DemoCopies.FileName);

if (args.Contains("--fix"))
{
	foreach (LlmsFile topic in topics)
		topic.WriteMapLine(map.Line);
	recipe.Write(DemoCopies.Update(recipe.Text));
}

List<string> errors = [];
foreach (LlmsFile file in topics.Prepend(main))
{
	if (file.Text.Length > MaxLength)
		errors.Add($"{file.Path} has {file.Text.Length} characters, at most {MaxLength} reach an agent. Move a section to another file, or make the text shorter.");
	foreach (string section in file.References().Where(section => !map.Has(section)))
		errors.Add($"{file.Path} refers to Section {section}, and no file has it.");
	foreach (int rule in file.RuleReferences().Where(rule => !main.Rules.Contains(rule)))
		errors.Add($"{file.Path} refers to rule {rule}, and {main.Path} does not have it.");
}

errors.AddRange(map.Errors());
errors.AddRange(DemoCopies.Errors(recipe));
foreach (LlmsFile topic in topics.Where(topic => topic.MapLine != map.Line))
	errors.Add($"{topic.Path}: the line \"{LlmsFile.MapLineStart}\" is missing or old. Run: dotnet run .github/scripts/llms-docs.cs -- --fix");

foreach (string error in errors)
	Console.Error.WriteLine($"error: {error}");
if (errors.Count == 0)
	Console.WriteLine($"{main.Path} and {topics.Count} files of docs/llms/: {map.Count} sections, the longest file has {topics.Prepend(main).Max(file => file.Text.Length)} of {MaxLength} characters.");
return errors.Count == 0 ? 0 : 1;
