# Instructions for AI agents

DbLive is a .NET library for database lifecycle management: migrations, code deployment, SQL unit tests and zero-downtime releases, for SQL Server and PostgreSQL. How DbLive behaves: [docs/llms.txt](docs/llms.txt), with the details in `docs/llms/`. Build and CI: [Development.md](Development.md).

Write everything in the repository in English.

## Tasks

Work items (features, bugs, chores) are Markdown files in `tasks/`, one file per task. GitHub Issues are only for reports of users: do not open one for our own work. Format, numbering and the template: [tasks/README.md](tasks/README.md). Read it before you create or close a task.

- **Folders.** Open tasks are in `tasks/`, finished ones in `tasks/done/`, rejected tasks and ideas in `tasks/rejected/`: the folder is the status. An idea that is not decided yet goes to `tasks/ideas/`, without a number.
- **Numbers.** A task takes the next free number, from `1000` on, across `tasks/`, `tasks/done/` and `tasks/rejected/`: `1000-<slug>.md`. So does a task found while working on another one; its `## Problem` starts with `Found while working on 1003.` Only a part split out of a task goes under its number: `1003-01-<slug>.md`. Write `1003`, not `#1003`, which GitHub links to an issue or a PR. Files numbered below `1000` follow an older scheme and keep their names.
- **Before proposing.** Look in `tasks/rejected/` first. Do not propose again what was rejected unless something changed since, and then say what changed.
- **Work.** Tick the checkboxes as you go. Findings, dead ends and decisions go to `## Notes`; mark facts confirmed by an experiment as verified. Write a decision of the maintainer with its date. Open questions are `- [ ] ...?` items, and the maintainer answers them.
- **Same commit.** A task file changes in the same commit as the code it describes. A change in DbLive behavior updates the reference for AI agents (the section in `docs/llms/`, and `docs/llms.txt` when a hard rule, a file name or a limitation changes) and the matching page under `docs/` in that commit too; the task lists them under `## Docs to update`.
- **Close.** When everything under `## Done when` is ticked:
  1. Write `## Release note` right after the title. It is required: GitHub Releases are built from it. Write for users of the packages: what changed, and what they must do to upgrade. Write `None.` when they see no change. Preview the notes: `dotnet run .github/scripts/release-notes.cs`.
  2. Correct the notes of other tasks closed since the previous release that your change makes wrong: a setting or type they name is removed or moved, a behavior they describe changed again. A release describes the change from the previous release, not the steps between. Search the preview for the names your change touches.
  3. Set `breaking: true` in the front matter when an upgrade needs a change on the user's side: a renamed file or setting, a changed call, a test that passed and now fails.
  4. Fill `## Result`: what changed, decisions taken, tests.
  5. Set `closed:` and `git mv` the file to `tasks/done/` in the same commit as the final change.
- **Reject.** Only the maintainer rejects a task or an idea. Do not delete the file:
  1. Write `## Rejected` right after the title: the maintainer's decision with its date, and why.
  2. Set `rejected:` in the front matter.
  3. `git mv` the file to `tasks/rejected/`. It keeps its name and number, and needs no `## Release note`.

## Tests

A recommendation: one problem, one test. Simple tests that check one thing are easier to write and to understand. For SQL tests see "One problem, one test" in [docs/llms/writing-tests.md](docs/llms/writing-tests.md).

## The `dblive` tables

A change after which an older DbLive misreads or miswrites the `dblive` tables (a new stored value, a dropped or renamed column, a `NOT NULL` column without a default), with a self-migration or in C# alone, raises `MinCompatibleVersion` to the version of the release. The rule and the release check: "Compatibility of the `dblive` tables" in [Development.md](Development.md).

## Commits and pull requests

`main` is the working branch. A push to it releases nothing, and one that changes only `tasks/` starts no CI. See "Releases" in [Development.md](Development.md).

- **Where.** When the maintainer asks to commit: a new task and a small change go to `main` directly, a larger change to a branch with the name of its task and to `main` through a pull request.
- **Push and release.** Push to `main` only when the maintainer asks for it. Only the maintainer starts a release: do not run the workflows CICD and "Publish Docs", not even as a dry run, unless asked.
- **Version.** The closed tasks decide it: major with `breaking: true`, minor with a `feature` that has a release note, patch otherwise. Commit messages and titles of pull requests have no effect.
