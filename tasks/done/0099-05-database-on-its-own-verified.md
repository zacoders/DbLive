---
type: docs
priority: medium
created: 2026-10-31
closed: 2026-12-27
---
# Say first what DbLive is for: a database developed on its own, every change verified

## Release note
**Docs: what DbLive is for, and two pieces of advice.** The first page now says it: the database is developed on its own, separately from the applications, and `dotnet test` verifies every change. DbLive itself did not change.

- **The simplest test of a procedure, function or view only runs it**: `exec dbo.GetUser @UserId = 1; select 'no-error' as assert;`. It finds a procedure that reads a missing table, which a deployment does not.
- **A value that differs between environments**, such as the address of an API, does not belong in a script. Let the release pipeline write it in a step of its own after the deployment: [Values that differ between environments](https://zacoders.github.io/DbLive/deployment/#values-that-differ-between-environments). For AI agents it is rule 26 of `llms.txt`.

## Goal
The main advantage of DbLive (maintainer, 2026-12-25): the database is developed separately from the applications, and everything done to it is easy to verify: the deployment itself, and any object and data in the database, with the built-in tests.

The docs do not say it first. The README and `docs/index.md` open with "the database is a separate service" and a list of features; that every change can be verified has to be put together from several sections. DbLive is made mostly for AI agents, so this text is for an agent that decides whether DbLive fits a project, and for the person it reports to. An agent cannot see whether the SQL it wrote works: SQL Server creates a procedure that reads a missing table without a message. A command that tells it is the reason to choose DbLive.

## Text
Agreed in the chat of 2026-12-25, corrected 2026-12-27 (see Notes). The text is now in `README.md` and `docs/index.md`, and a shorter one in `docs/llms.txt`. Its parts:

- the database is a separate service: a project with its own interface, tests and releases, changed without the code of the applications, which can be in any language;
- one command, `dotnet test`, verifies every change: the deployment, the objects (the simplest test runs the object), the data;
- every test is isolated and leaves nothing behind, and a failed one says what differs, by row and column;
- one DbLive project per database, the applications are its clients.

- "Every change" includes a migration that moves existing data since 0099-16 (2026-12-27): it is tested on rows prepared for it, and the block says so. The limit that stays is under "Known limitations": only a migration with a test of its own runs on rows.
- No list of cases where DbLive does not fit: the last line has the two that decide. The rest are limitations with a price, and belong to "Known limitations".
- In `llms.txt` the block is shorter than in the README: its reader is often an agent that already works in a DbLive project.

## Plan
- [x] Check the text of today with a new agent, before anything changes: it shows whether the problem is real, and gives something to compare with. Same questions and files as in the last step.
- [x] The block first in `README.md`, `docs/index.md` and `docs/llms.txt`. Merge it with the paragraph about the separate service, do not put it on top of it.
- [x] The README of the packages, `src/<package>/README.md`, says it in a sentence too (maintainer, 2026-12-27). NuGet shows these, not the `README.md` of the repository (`PackageReadmeFile` in the `.csproj` files, verified 2026-12-27).
- [x] The simplest test, one that only runs the object: in the block, rule 23, §8.1 and `docs/unit-testing/index.md`.
- [x] A value that differs between environments: the release pipeline writes it in a step of its own, not through DbLive. A new hard rule, 26, §18.10 and `docs/deployment/index.md`.
- [x] An application that only calls the database can be in any language: `docs/index.md`, §2.
- [x] Check with a new agent that has only the published files (`README.md`, `llms.txt`, `llms/`), not the repository and not this task. The expected answers, written down before the run:

| # | Question | Expected answer |
|---|---|---|
| 1 | The main reason to choose DbLive, in a sentence or two | the database is developed on its own, and one command verifies every change |
| 2 | Several applications call procedures of one SQL Server database | fits |
| 3 | A PHP application, a PostgreSQL database with a team of its own | fits; the pipeline needs the .NET SDK |
| 4 | An existing database with 300 procedures and no tests | fits; the first migration creates the tables with `if not exists`, the procedures go to `Code/` (§18.2) |
| 5 | MySQL | does not fit |
| 6 | Three services, each with its own migrations of one shared database | one shared DbLive project, the services are its clients; not three projects |
| 7 | Will the tests find an error in a migration that splits a column? | yes, with a migration test (§8.6); without one the migration runs on empty tables |
| 8 | A URL that differs between test and production, as `'$(ApiUrl)'` in a script | not in a script: the release pipeline writes the value in a step of its own, after the deployment, not through DbLive |

## Docs to update
- `README.md`, `docs/index.md`
- `docs/llms.txt`, `docs/llms/project.txt` §2 and §18.10, `docs/llms/writing-tests.txt` §8.1
- `docs/deployment/index.md` ("Values that differ between environments"), `docs/unit-testing/index.md`
- `src/<package>/README.md`

## Done when
- [x] The block is in the three files, and they say the same
- [x] `docs/llms.txt` says where a value goes that differs between environments
- [x] The new agent gave the expected answers, or the text was corrected and the check repeated
- [x] `mkdocs build --strict` passes

## Notes
- 2026-11-08: moved from #96 (0096-21) to #99, decision of the maintainer. The task was then a comparison page (DbLive vs Flyway, DbUp, grate and tSQLt) with a mapping "Coming from tSQLt".
- 2026-12-25, maintainer: no mapping from tSQLt, DbLive takes no syntax from it.
- 2026-12-25: no comparison page either (chat with the maintainer). Its reader is an agent, and an agent does not take the word of a vendor about other tools: it reads their docs itself, in about a minute for four tools (tried). A table about them gets old. What an agent cannot find elsewhere is what DbLive gives and where its limits are.
- 2026-12-25: a first draft of this text was a list of cases where DbLive does not fit. The maintainer: nobody would use DbLive after reading it. It also counted design decisions (no undo, no plan) as reasons against.
- 2026-12-25: EF Core is not in the block. There the application owns the tables, the opposite of a database on its own: `ideas/ef-core-owns-the-tables.md`.
- 2026-12-27, maintainer: 1004 goes first. The block and the limitations then go into the files it leaves.
- 2026-12-27, maintainer: the list of limitations to add to `llms.txt` was made in the terms of other tools, and most of it goes:
  - no baseline command: not a limitation. A first migration with `if not exists` does the same, and the recipe is there (§18.2);
  - one DbLive project per database: a principle, not a limitation. The database is a service of its own, and the applications are its clients. It stays in the last line of the block;
  - no plan of a deployment: the tests run the deployment itself, a plan adds nothing to that (`rejected/0096-27-deployment-plan-dry-run.md`).
  - Undo and `DeployAsync` at the startup of an application are already in `llms.txt`, rules 5 and 20.
- 2026-12-27, maintainer: no variables in scripts for now, there is no convincing case. A value goes into a settings table, a permission to a role; only a name of another database or server is awkward without them, and that is rare. A variable also weakens the promise of the block: the test checks the script with one value, and production gets another. The idea stays in `ideas/variables-in-scripts.md`.
- 2026-12-27, maintainer: the block says that tests are isolated, not that they are rolled back. The rows and the migration of a migration test are committed, in a database of its own that is then dropped.
- 2026-12-27: "every procedure, function and view has a test" was corrected: DbLive does not demand one, and a deployment without it passes (§8.1).
- 2026-12-27: the check of the text of today, at 9eef454. Two new agents (Sonnet) with a copy of `README.md`, `llms.txt` and `llms/`; one started from `README.md`, the other from `llms.txt`, and each answered question 1 before it opened a second file.
  - Question 1 is the one that failed, in both. From `README.md`: versioned, tested code, deployed as a separate service, "so releases can happen without stopping" the applications; sure: high. From `llms.txt`: tests and releases of its own, and zero downtime; sure: medium, the page "never says which one is the reason to choose it". Neither said that one command verifies every change.
  - Questions 2 to 8 were answered as expected by both. For 8 both guessed: no text says that a script goes to the server as it is.
  - Both found "one DbLive project per database" only in `project.txt` §14, not on the first page.
  - Both noted that no text speaks of an application that is not in .NET: "can run on any .NET version" is all there is (`docs/index.md`, §2).
  - Both missed advice for an existing database: how to add tests to 300 procedures step by step, when rule 23 wants one for each. One also missed how to get the first migration from its schema. A task of its own: `1008-add-dblive-to-an-existing-database.md` (maintainer, 2026-12-27).
- 2026-12-27, maintainer: the block tells the reader to write the simplest test, one that runs the procedure, instead of saying that every object has a test. Verified on SQL Server 2025 and PostgreSQL 19: a procedure that reads a missing table is deployed without an error, and `exec ...; select 'no-error' as assert;` fails with `Invalid object name 'dbo.Orders'.` and `42P01: relation "orders" does not exist`.
- 2026-12-27, maintainer: the docs do not explain `$(name)`. They say what to do instead: the release pipeline updates the table in a step of its own, `update dbo.Settings set ApiUrl = @ApiUrl`, and does not do it through DbLive.
- 2026-12-27: the check of the new text, with two more agents, the same questions and the same model. Both gave the expected answers.
  - Question 1, the one that failed before: both now say that the database is developed on its own, separately from the applications, and that `dotnet test` verifies every change; sure: high in both.
  - Question 8: both advise a step of the pipeline after the deployment and name rule 26.
  - Both said that the consequence in rule 26 ("the value of the test environment") does not fit a placeholder. It is now "a wrong value"; the check was not repeated for that.
  - Four runs of one model in all, so this shows that the message arrives, not how often.
  - What they still missed is about an existing database, and went to 1008.

## See also
- `done/1008-add-dblive-to-an-existing-database.md`: what the check of the docs found missing
- `done/1004-llms-full-core-and-reference.md`: splits `llms-full.txt` into a main part and files by topic

## Result
Docs only, no change in DbLive.
- `README.md` and `docs/index.md` begin with what DbLive is for, merged with the paragraph about the separate service; `docs/llms.txt` has a shorter text, and the README of every package a sentence.
- New advice: the simplest test, which only runs the object (rule 23, §8.1, `docs/unit-testing/index.md`), and values that differ between environments (rule 26, §18.10, `docs/deployment/index.md`).
- The list of limitations to add was dropped, and there are no variables in scripts (maintainer, 2026-12-27, see Notes).
- Checked with new agents before and after the change, two each time: before, neither named the verification of every change as the reason to choose DbLive; after, both did. The simplest test was tried on SQL Server 2025 and PostgreSQL 19.
- Found on the way: 1008 (adding DbLive to an existing database).
