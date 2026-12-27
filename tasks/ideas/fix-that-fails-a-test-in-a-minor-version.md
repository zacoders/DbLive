---
created: 2026-12-27
---
# A fix after which only a wrong test fails goes into a minor version

## Idea
`docs/versioning.md` is stricter than Semantic Versioning: a fix after which a test fails that passed only by mistake is a breaking change, so it needs a major version. Semantic Versioning counts a fix of wrong behavior as a patch. So a fix of a few lines, released alone, would make a new major version: with 1003 a SQL test on SQL Server stops at `UnitTestItemTimeout`, as the docs already said.

Many major versions have a price: users put them off, and the fixes in them too, and "Breaking changes" says less when a removed package stands next to an exact timeout. The strict rule has a value too: a minor or patch version never fails the CI of a user, and DbLive changes production databases.

The proposal is one narrow exception. A fix is not `breaking: true` when all of this is true:

1. It makes DbLive do what the docs already say.
2. Only a SQL test or the deployment test can fail after it, not a deployment, and no file, setting or call has to change.
3. A usual project does not notice it.

Such a fix goes into a minor version, and its release note says who can see it and what to do.

Of the 13 breaking tasks closed since 2.0.0, two may fit: 1003 and 0099-17-01 (`rows` missed a difference in an array of ranges with a NULL element). The others do not: 1001 and 1002, for example, can stop a deployment.

What already keeps the number of major versions low: breaking changes are collected in one branch and released together, since every merge to `main` is a release. 3.0.0 is a major version with or without this idea.

Came up 2026-12-27, after 1003: the maintainer asked whether a small breaking change should make a new major version.

## Open questions
- [ ] Is it worth an exception, or is collecting breaking changes in one branch enough? DbLive has no users besides the maintainer yet (`dotnet-11.md`), so a major version costs little now.
- [ ] Minor or patch? Minor: a patch that fails a test is a surprise. But then `docs/versioning.md` can no longer say "Nothing" under "What you do to upgrade" for a minor version.
- [ ] How does a task say it? `VersionBump.cs` takes the version from `breaking` and `type`: a `bug` without `breaking: true` gives a patch, and a PR title with `feat:` fails the check then. A new value in the front matter, for example `breaking: tests`?
- [ ] Where does its note stand in the release notes: under "Fixes", or in a group of its own before them?
- [ ] Who decides that "a usual project does not notice it"? It is a judgment, and an agent that closes a task needs a clear rule. When in doubt, `breaking: true`?

## What it would change
- `docs/versioning.md`: the table and the definition of a breaking change; `docs/llms/project.txt` Section 2 ("Versions")
- `AGENTS.md`, `tasks/README.md`: when to set `breaking: true`
- `Development.md`, "Releases"; `.github/scripts/release-notes/` (`ClosedTask.cs`, `VersionBump.cs`, `ReleaseNotes.cs`)

## See also
- `tasks/done/0096-19-release-process.md`: where the versioning policy comes from
