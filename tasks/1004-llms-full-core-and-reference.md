---
type: docs
priority: high
created: 2026-11-26
---
# Split `llms-full.txt` into a core for every task and a reference of the details

## Problem
`llms.txt`, `README.md`, `docs/ai-agents.md` and the README of every package tell an agent to read `docs/llms-full.txt` first. An agent does not get it as a whole:

- **By its URL** (verified 2026-12-27 with WebFetch of Claude Code, on the published file of 2.0.0, 227 500 characters): the first 39 943 characters came as they are, the next 100 000 as a summary written by a model, and the last 87 557 were not read. The exact text ended in §5. Of the limitations (§19) the agent saw nothing.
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
Proposed, not decided yet: see the open questions.

**The core**, a new file `docs/llms-core.txt`, that an agent reads in full. At most 39 000 characters, so that WebFetch returns it as it is. It has:
- what DbLive is, and the limitations (§1, §19);
- the hard rules, one or two lines each, with the numbers they have now. The longest now, rules 22, 14, 21 and 19, have more than 1000 characters each;
- the project: the template, the `.csproj` property, the deployer (§3);
- the folders and the table of file names (§4, §4.1);
- the settings and the item settings, one line each (§9.2, §9.3);
- one table instead of the prose of §6, §6.1, §7 and §10 about how each script runs: the kind of script (migration, breaking script of a migration, code file, breaking script of the Code folder, BeforeDeploy and AfterDeploy, `setup.test.sql`, test) × its transaction, isolation level, timeout setting, retried or not, row in the `dblive` tables;
- the assert values and `expect`, with an example of each kind of test (§8.3, §8.4, §8.6);
- the order of `DeployAsync` (§12);
- the recipes of every day: a table, a column, a rename, a new contract of a procedure, running one test (§18).

Each statement links to the section of the reference that has the details.

**The reference** stays `docs/llms-full.txt`, for an agent to search and read in parts: an exception name, a setting, an error message. Its address and its section numbers do not change:
- the README of the packages that are already on NuGet and the `AGENTS.md` of users name the file, and cannot be corrected;
- `Development.md`, `docs/versioning.md`, the comments in `src/` and closed tasks refer to its sections, and the file itself does so more than 400 times.

Its first lines send an agent to the core. §0 becomes that link: the details of a long rule move to the section the rule names, if they are not there yet.

**`llms.txt`** becomes an index again. Its "Key facts an agent must not get wrong" repeat §0, so they are replaced by the link to the core.

## Open questions
- [ ] Two files, `llms-core.txt` and `llms-full.txt`, or one file with the core first? Proposed: two. By URL an agent always gets the beginning of one long file, so the core would arrive in both cases, but with one file it also pays for the summary of the rest, and a copy in the repository is still read in parts.
- [ ] How do the two stay consistent? Proposed: the core has the rule, the reference has the behavior and the reason. A short fact (a default, a file name) may be in both. A check in CI fails when the core is over its size or links to a section that the reference does not have.
- [ ] Is the text of the reference made shorter in this task? Proposed: no, it is only moved. §8 has doubled in a month and needs a task of its own.

## Plan
- [ ] The answers to the open questions
- [ ] Write the core
- [ ] The reference: the first lines, §0, the details of the long rules moved to their sections
- [ ] `llms.txt` as an index
- [ ] The check in CI, if it is decided
- [ ] The links to `llms-full.txt` as the file to read first go to the core
- [ ] Try the core on a new agent that has only the published files, not the repository and not this task. In a project made from the template: (1) add a table and a procedure with its test; (2) rename a column that has rows, without downtime; (3) fix a deployment that fails with an exception. Write the expected files down before the run

## Docs to update
- `docs/llms-core.txt` (new), `docs/llms-full.txt`, `docs/llms.txt`
- `docs/ai-agents.md`: the files, and the section that users paste into `AGENTS.md`
- `README.md`, the `README.md` of the packages in `src/`
- `AGENTS.md`, `tasks/README.md`, `.github/pull_request_template.md`: which file a change in behavior updates

## Done when
- [ ] The core has at most 39 000 characters, and WebFetch returns it without a summary (verified after the release, when the file is published)
- [ ] No fact of `llms-full.txt` is lost: what left §0 is in the core or in its section
- [ ] The section numbers of the reference are the same
- [ ] The new agent did the three tasks as expected, or the core was corrected and the run repeated
- [ ] `mkdocs build --strict` passes

## Notes
- 2026-11-26: came up as an idea in a review of the docs by an agent that played a new user (chat with the maintainer).
- 2026-12-27, maintainer: the idea is taken into work, before 0099-05.
- 2026-12-27: other tools than WebFetch of Claude Code were not tried; their limits may be lower.

## See also
- `0099-05-database-on-its-own-verified.md`: its text goes into the files that this task leaves
- `ideas/template-agent-rules-file.md`: a rules file in the template, which could be a short form of the core
- `ideas/simulated-users-from-docs.md`: a wider way to measure whether the docs are enough
