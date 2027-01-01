---
type: docs
priority: high
created: 2026-11-26
closed: 2026-12-27
---
# Split `llms-full.txt` into a main part for every task and files by topic

## Release note
**The reference for AI agents is now [`llms.txt`](https://zacoders.github.io/DbLive/llms.txt) and files by topic.** `llms-full.txt` had 300 KB, and an agent that opened it by its address got only the beginning. `llms.txt` has the hard rules, the file names and the limitations, and says which file to open for which task.

If the `AGENTS.md` or `CLAUDE.md` of your project names `llms-full.txt`, change it to `https://zacoders.github.io/DbLive/llms.txt`. The old address stays and leads there. The text to paste is in [For AI agents](https://zacoders.github.io/DbLive/ai-agents/).

## Problem
`llms.txt`, `README.md`, `docs/ai-agents.md` and the README of every package tell an agent to read `docs/llms-full.txt` first. An agent does not get it as a whole:

- **By its URL** (verified 2026-12-27 with WebFetch of Claude Code, on the published file of 2.0.0, 227 500 characters): the first 39 943 characters came as they are, the next 100 000 as a summary written by a model, and the last 87 557 were not read: the tool offers to read on with a second request. The exact text ended in §5. Of the limitations (§19) the agent saw nothing.
- **From a copy in the repository:** the Read tool of Claude Code refuses more than 25 000 tokens without a flag, so an agent reads the file in several parts (counted on dfe4558: 84 000 tokens in all).

So an agent misses rules and does not know it. An agent that does read everything spends about 40% of a context of 200 000 tokens before it has read a file of the project.

The file grows: 227 KB on 2026-11-26, 316 KB on 2026-12-27, about 117 000 tokens at the same ratio.

Most of it is needed rarely: arrays with NULL elements in Npgsql, the Kelvin sign in paths, PgBouncer, In-Memory OLTP. The tasks of every day (a migration, a procedure and its test, a breaking script, a release) need the hard rules, the file names, the settings, the assert values, the order of a deployment and the recipes.

| Section | KB on 2026-11-26 | KB on 2026-12-27 |
|---|---|---|
| 8. SQL tests | 29 | 63 |
| 17. Exceptions: cause and fix | 28 | 38 |
| 18. Recipes | 16 | 30 |
| 11. C# API | 17 | 26 |
| 13. xUnit integration | 11 | 18 |
| 6. Code objects | 17 | 18 |
| 10. Transactions and timeouts | 14 | 18 |
| 5. Migrations | 14 | 15 |
| 0. Hard rules | 12 | 14 |
| 4. Scripts folder | under 10 | 14 |
| 9. `settings.json` | 12 | 12 |
| the other 9 sections | | under 10 each, 49 together |

## Fix
The main part with a table of contents, and the details in files by topic. An agent reads the main part always, and of the rest only what the task at hand needs.

**The main part is `docs/llms.txt`**, about 17 000 characters. It has:
- what DbLive is, and the limitations (§1, §19);
- the hard rules, one or two lines each, with the numbers they have now. They have to be here: an agent does not open a file about a danger it does not know of. The details of the long rules (22, 14, 21 and 19 have more than 1000 characters each) move to their sections, if they are not there yet;
- the table of file names (§4.1);
- the table of contents. Each line says when to open the file, not only what is in it: "before you write a migration that changes existing rows", "when a deployment or a test fails with an exception".

It replaces "Key facts an agent must not get wrong", which repeats §0 today. The llms.txt format allows text before the lists of links, but no headings in it: bold labels instead.

**The details are in `docs/llms/<topic>.txt`**, each at most 39 000 characters, so that WebFetch returns a file as it is, in one request. By URL an agent cannot search, so a file has everything for its task, the recipes too. Sizes with the text of today:

| File | Sections | KB |
|---|---|---|
| `project.txt` | 2, 3, 14, 18.1, 18.2, 18.10, 18.11 | 26 |
| `files-and-settings.txt` | 4, 9 | 26 |
| `migrations.txt` | 5, 8.6, 18.3, 18.4, 18.5, 18.7, 18.9 | 27 |
| `code.txt` | 6, 7, 18.6 | 28 |
| `writing-tests.txt` | 8.1, 8.3, 8.4, 8.5 | 36 |
| `running-tests.txt` | 8.2 | 20 |
| `test-frameworks.txt` | 11.6, 13, 18.12 | 27 |
| `deployment.txt` | 10, 12, 18.8 | 29 |
| `csharp-api.txt` | 11 without 11.6 | 22 |
| `database.txt` | 15, 16 | 17 |
| `exceptions.txt` | 17 | 38 |

`exceptions.txt` is at the limit, so it is split in two: 17.1, the build and a deployment, and `test-failures.txt` with 17.2, the SQL tests. `deployment.txt` starts with one table of how each script runs: the kind of script × its transaction, isolation level, timeout setting, retried or not, row in the `dblive` tables. Today this is prose in §6, §6.1, §7 and §10.

The sections keep their numbers: `Development.md`, `docs/versioning.md`, the comments in `src/` and closed tasks refer to them, and the text itself does so more than 400 times.

**`llms-full.txt` is not needed any more** (maintainer, 2026-12-27): it is too long for every model. Its address keeps a few lines that send an agent to `llms.txt`: the README of the packages that are already on NuGet and the `AGENTS.md` of users name it, and cannot be corrected.

## Open questions
- [x] Two files, a core and a reference, or one file with the core first? Neither: the main part and files by topic (maintainer, 2026-12-27, see Notes).
- [x] A check in CI that fails when a file is over its size, or a text refers to a section that does not exist? Yes (maintainer, 2026-12-27). The reference grew by 39% in a month.
- [x] Is the text of the reference made shorter in this task? No, it is only moved (maintainer, 2026-12-27). §8 has doubled in a month and needs a task of its own.

## Plan
- [x] The answers to the open questions
- [x] Move the sections of `llms-full.txt` to `docs/llms/`, without a change of the text
- [x] Write the main part in `llms.txt`
- [x] `llms-full.txt` only sends an agent to `llms.txt`
- [x] The check in CI, `.github/scripts/llms-docs.cs`, in `docs.yml`
- [x] The links to `llms-full.txt` as the file to read first go to `llms.txt`
- [x] Try it on a new agent that has only the published files, not the repository and not this task. In a project made from the template: (1) add a table and a procedure with its test; (2) rename a column that has rows, without downtime; (3) fix a deployment that fails with an exception. Write down before the run the expected result and the files of `docs/llms/` it should open: an agent that did not open the right one shows a bad line in the table of contents

## Docs to update
- `docs/llms.txt`, `docs/llms/*.txt` (new), `docs/llms-full.txt`
- `docs/ai-agents.md`: the files, and the section that users paste into `AGENTS.md`
- `README.md`, the `README.md` of the packages in `src/`
- `AGENTS.md`, `tasks/README.md`, `Development.md`, `.github/pull_request_template.md`: which file a change in behavior updates

## Done when
- [x] `llms.txt` and every file of `docs/llms/` have at most 39 000 characters. That WebFetch returns them without a summary can be seen only on the published files: a check in "After a release" of `Development.md`
- [x] No fact of `llms-full.txt` is lost: what left §0 is in the main part or in its section
- [x] The section numbers are the same; 17 got the parts 17.1 and 17.2
- [x] `llms-full.txt` in the built site leads to `llms.txt`
- [x] The new agent did the three tasks as expected and opened the right files, or the text was corrected and the run repeated
- [x] `mkdocs build --strict` passes

## Notes
- 2026-11-26: came up as an idea in a review of the docs by an agent that played a new user (chat with the maintainer).
- 2026-12-27, maintainer: the idea is taken into work, before 0099-05.
- 2026-12-27, maintainer: proposed a main part, a table of contents and sections, so that an agent reads only what it needs at the moment, and left the choice to the agent. It replaced the first proposal, `llms-core.txt` next to one `llms-full.txt`: by URL the end of one long file does not arrive with the first request, so an agent would easily miss §17.
- 2026-12-27: other tools than WebFetch of Claude Code were not tried; their limits may be lower.
- 2026-12-27, maintainer: yes to the check in CI, and the text is only moved, not made shorter. `llms-full.txt` is not needed any more: it is too long for every model.
- 2026-12-27: the trial, expected results written before the run. Two projects from the template on packages of this branch, each with the text of `docs/ai-agents.md` in `AGENTS.md` and a copy of `llms.txt` and `llms/`. Two new agents on a smaller model (Sonnet), which know nothing of this task.

  | Task | Expected in the project | Files it should open |
  |---|---|---|
  | A1, SQL Server: a table of orders and two procedures, one rejects a wrong amount | a new migration with a timestamp; `Code/dbo.<name>.sql` with a `.test.sql` for each; the rejected amount tested with `expect` | `migrations`, `writing-tests` |
  | A2, SQL Server: `Users.Name` becomes `FullName` without downtime, 2 million rows, the old application goes on | the applied migration untouched; a migration that adds the column, copies the rows and keeps both columns in sync; a migration test with rows; `<version>.breaking.sql` drops the trigger and the old column; the old `GetUser` still returns `Name` until the breaking phase | `migrations`, `code` |
  | B, PostgreSQL: `dotnet test` fails, a migration adds a column and runs `create index concurrently` in one file | the index alone in a version of its own, with `<name of the script>.settings.json` and `"TransactionWrapLevel": "None"`; re-runnable | `exceptions` or `migrations`, `files-and-settings` or `migrations` |
- 2026-12-27: the result of the trial. Both agents did all tasks as expected in the first run, so the text was not corrected. `dotnet test`: 10 of 10 in A, 3 of 3 in B (run again after the agents, verified).
  - Opened, by their own reports: A `llms.txt`, `migrations`, `writing-tests` for the first change, then `code`, `deployment`, `files-and-settings`, a part of `csharp-api`; B `llms.txt`, `migrations`, `deployment`, parts of `code` and `files-and-settings`. Neither read all of the reference.
  - Both opened `files-and-settings` only after they had written the settings file, to check it: Section 18.7 in `migrations.txt` has enough for it.
  - B did not open `exceptions`: the error of PostgreSQL was clear, and Section 18.7 has the fix. So the trial says nothing about `exceptions.txt` and `test-failures.txt`.
  - What they missed in the text is 1005, and `ideas/migration-lock-timeout.md` (B set a `lock_timeout` on its own).

## See also
- `0099-05-database-on-its-own-verified.md`: its text goes into the files that this task leaves
- `ideas/template-agent-rules-file.md`: a rules file in the template, which could be a short form of the main part
- `ideas/simulated-users-from-docs.md`: a wider way to measure whether the docs are enough

## Result
- `docs/llms.txt` is the main part, 16 600 characters: what DbLive is, the 25 hard rules with their old numbers, the file names, the limitations, and the list of the files with the tasks each one is for.
- `docs/llms/` has 12 files by topic, the longest 37 148 characters. The sections were moved without a change of the text and keep their numbers. New are a table of how each kind of script runs (§10), and the details of the long rules that their sections did not have (§3.1, §4.1, §8.1, §8.2, §8.3, §8.6, §18.10).
- `docs/llms-full.txt` only leads to `llms.txt`.
- `.github/scripts/llms-docs.cs`, run by `docs.yml`, checks the length, the references to sections and rules, and the lists of the files. Verified with files broken on purpose.
- Found on the way: 1005 (the recipe for renaming a column), 1006 (Section 8 made shorter).
