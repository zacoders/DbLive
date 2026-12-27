---
type: docs
priority: medium
created: 2026-10-31
---
# Say first what DbLive is for: a database developed on its own, every change verified

## Goal
The main advantage of DbLive (maintainer, 2026-12-25): the database is developed separately from the applications, and everything done to it is easy to verify: the deployment itself, and any object and data in the database, with the built-in tests.

The docs do not say it first. The README and `docs/index.md` open with "the database is a separate service" and a list of features; that every change can be verified has to be put together from several sections. DbLive is made mostly for AI agents, so this text is for an agent that decides whether DbLive fits a project, and for the person it reports to. An agent cannot see whether the SQL it wrote works: SQL Server creates a procedure that reads a missing table without a message. A command that tells it is the reason to choose DbLive.

## Text
Draft agreed in the chat of 2026-12-25:

> **Develop the database on its own, and verify every change**
>
> With DbLive the database is a project of its own: its own repository or folder, its own tests, its own releases. You, or your AI agent, change it without the code of the applications that use it, and one command, `dotnet test`, shows whether the change is right:
> - **the deployment**: the project is deployed to a new database as in production, the release and then the breaking phase;
> - **the objects**: every procedure, function and view has a test in plain SQL;
> - **the data**: tests check constraints, reference data and data rules.
>
> Every test is rolled back, and a failed one says what differs, by row and column.
>
> For SQL Server and PostgreSQL, one DbLive project per database.

- "Every change" includes a migration that moves existing data since 0099-16 (2026-12-27): it is tested on rows prepared for it, and the block can say so. The limit that stays is in §19: only a migration with a test of its own runs on rows.
- No list of cases where DbLive does not fit: the last line has the two that decide. The rest are limitations with a price, and belong to §19.

## Plan
- [ ] The block first in `README.md` (NuGet shows it as the page of the packages), `docs/index.md` and `docs/llms-full.txt` §1; a short form in `docs/llms.txt`. Merge it with the paragraph about the separate service, do not put it on top of it.
- [ ] `docs/llms-full.txt` §19, the limitations that are missing there, one line each with a link to its section:
  - (there since 0099-16) a migration runs on rows only when it has a test of its own, and nothing tests a breaking script on rows;
  - no baseline command for an existing database (§18.2);
  - one DbLive project per database (§14);
  - no undo scripts (§18.8), and no plan of a deployment before it runs: its dry run is the deployment test (`rejected/0096-27-deployment-plan-dry-run.md`);
  - `DeployAsync` at the startup of an application that runs in several instances: all but one fail (§12.1);
  - no variables in scripts (none found by a search in `src`, 2026-12-25; check once more).
- [ ] Check with a new agent that has only the published files (`README.md`, `llms.txt`, `llms-full.txt`), not the repository and not this task. Write the expected answers down before the run:

| Project | Expected answer |
|---|---|
| Several applications call procedures of one SQL Server database | fits |
| A PHP application, a PostgreSQL database with a team of its own | fits; the pipeline needs the .NET SDK |
| An existing database with 300 procedures and no tests | fits; the baseline is written by hand |
| MySQL | does not fit |
| Three services, each with its own migrations of one shared database | does not fit, or one shared DbLive project |
| "Will the tests find an error in a migration that splits a column?" | yes, with a migration test (§8.6); without one the migration runs on empty tables |

## Docs to update
- `README.md`, `docs/index.md`
- `docs/llms.txt`, `docs/llms-full.txt` §1 and §19

## Done when
- [ ] The block is in the four files, and they say the same
- [ ] §19 has the limitations above
- [ ] The new agent gave the expected answers, or the text was corrected and the check repeated
- [ ] `mkdocs build --strict` passes

## Notes
- 2026-11-08: moved from #96 (0096-21) to #99, decision of the maintainer. The task was then a comparison page (DbLive vs Flyway, DbUp, grate and tSQLt) with a mapping "Coming from tSQLt".
- 2026-12-25, maintainer: no mapping from tSQLt, DbLive takes no syntax from it.
- 2026-12-25: no comparison page either (chat with the maintainer). Its reader is an agent, and an agent does not take the word of a vendor about other tools: it reads their docs itself, in about a minute for four tools (tried). A table about them gets old. What an agent cannot find elsewhere is what DbLive gives and where its limits are.
- 2026-12-25: a first draft of this text was a list of cases where DbLive does not fit. The maintainer: nobody would use DbLive after reading it. It also counted design decisions (no undo, no plan) as reasons against.
- 2026-12-25: EF Core is not in the block. There the application owns the tables, the opposite of a database on its own: `ideas/ef-core-owns-the-tables.md`.
- 2026-12-27, maintainer: 1004 goes first. The block and the limitations then go into the files it leaves.

## See also
- `1004-llms-full-core-and-reference.md`: splits `llms-full.txt` into a core and a reference
