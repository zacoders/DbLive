#!/usr/bin/env dotnet
// The version and the notes of the next release, from the tasks closed since the previous one ("Releases" in Development.md).
//
//   dotnet run .github/scripts/release-notes.cs               what the next release of this branch would be
//   dotnet run .github/scripts/release-notes.cs -- --release  what a release does
//
// --release         also fails when there is nothing to release: no closed task has a note for the users
// --output <file>   write the notes alone to the file, the text of the GitHub Release
//
// Prints the version, the errors and the notes. In a workflow they also go to the summary of the run, and the version is
// the output "version" of the step.
//
// Fails (exit code 1) when a closed task has no "## Release note", when MinCompatibleVersion changed since the previous
// release and is not the version of the next one ("Compatibility of the dblive tables" in Development.md), when a
// PublicAPI.Unshipped.txt has lines, and when a symbol left a PublicAPI.Shipped.txt and the version is not major
// ("The public API" in Development.md). The notes are written in any case, next to the errors.
//
// This file is the outline. Each step is a file in release-notes/:
//   ClosedTask.cs      the tasks moved to tasks/done/, their front matter and release note
//   VersionBump.cs     the version that the closed tasks need
//   Compatibility.cs   MinCompatibleVersion must be the version of the release that changed it
//   PublicApi.cs       the public API files: Unshipped moved to Shipped, a removed symbol only in a major version
//   ReleaseNotes.cs    the Markdown
//   Git.cs, GitHubActions.cs, Options.cs
// and public-api/ApiFile.cs of public-api.cs, which reads the public API files.

#:include release-notes/ClosedTask.cs
#:include release-notes/VersionBump.cs
#:include release-notes/Compatibility.cs
#:include release-notes/PublicApi.cs
#:include public-api/ApiFile.cs
#:include release-notes/ReleaseNotes.cs
#:include release-notes/Git.cs
#:include release-notes/GitHubActions.cs
#:include release-notes/Options.cs

using System.Text;

Console.OutputEncoding = Encoding.UTF8;
var options = Options.Parse(args);
Environment.CurrentDirectory = Git.Run("rev-parse", "--show-toplevel").Trim();

// What is released, and its version.
string previous = Git.PreviousRelease();
List<ClosedTask> tasks = ClosedTask.AddedSince(previous);
VersionBump bump = VersionBump.NeededBy(tasks);
string version = bump.Next(previous);

// The checks.
var errors = new List<string>();
errors.AddRange(ClosedTask.Check(tasks));
errors.AddRange(Compatibility.Check(previous, version));
errors.AddRange(PublicApi.Check(previous, version));
if (options.Release)
	errors.AddRange(ClosedTask.CheckAnyListed(tasks, previous));

// The version and the errors come first, then the notes.
string notes = ReleaseNotes.Changes(tasks, previous, version) + ReleaseNotes.ChangelogLink(previous, version);
string summary = ReleaseNotes.Summary(previous, version, bump, errors) + notes;

Console.Write(summary);
GitHubActions.AddSummary(summary);
GitHubActions.SetVersion(version);
if (options.Output is not null)
	File.WriteAllText(options.Output, notes);

foreach (string error in errors)
	GitHubActions.WriteError(error);
return errors.Count == 0 ? 0 : 1;
