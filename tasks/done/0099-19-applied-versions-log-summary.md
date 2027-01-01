---
type: feature
priority: medium
created: 2026-11-26
closed: 2026-12-25
---
# A summary of the applied migrations in the log instead of the list

## Release note
The deployment log has a summary of the applied migrations instead of the list of all their versions, which grew with the project:

```
[INF] Applied migrations in target database: 1243, the latest 20260808104925.
[INF] Migrations to apply: 2.
```

The message of `DatabaseAheadOfProjectException` names the first 20 versions that the project does not have and the number of the others; `Versions` has all of them, as before. No change is needed to upgrade, unless you parse the line `Applied migration versions in target database: ...`.

## Goal
The log of a deployment says where the database is in one short line, whatever the size of the project:

```
[INF] Applied migrations in target database: 1243, the latest 20260808104925.
[INF] Migrations to apply: 2.
```

Taken into work on 2026-12-25 (maintainer, chat), from a review of the ideas before 3.0.0, and planned for 3.0.0. It is not a breaking change.

## Problem
Every deployment logs all applied migration versions in one line:

```
[INF] Applied migration versions in target database: 20250101120000, 20250102093000, ...
```

The line grows with the project. A project with 2 000 migrations writes about 30 KB of versions on every deployment, which is hard to read in a console or a CI log. For an AI agent that reads the log, the line takes a part of its context and says nothing it needs. The list does not help much either: the applied versions are in `dblive.migration` (`docs/llms-full.txt` Section 15, the query "applied versions and their state"), and every migration the deployment applies logs its own `Deploying Migrations/...sql` line.

The line came with the switch to timestamp versions (#87). Before, a single "current migration version" was logged; with versions applied out of order there is no single one, so the whole set was logged.

The same problem in an exception: `DatabaseAheadOfProjectException` puts every missing version into its message. When a folder of old migrations is deleted from the project, the message holds all of them.

## Where
- `src/DbLive/Deployers/Migrations/MigrationsDeployer.cs:38` (`GetMigrationsToApplyAsync`) and `DeployAsync`
- `src/DbLive/Deployers/Migrations/DatabaseAheadOfProjectException.cs`

## Fix
- [x] The two lines above. The count and the latest version say where the database is. The migrations to apply as a count, not a list: on an empty database of an old project all 1 243 are pending, and the list would be the same problem.
- [x] `none` stays for a database without applied migrations; `No migrations to apply.` stays for nothing to apply.
- [x] Structured properties (`{AppliedCount}`, `{LatestAppliedVersion}`, `{ToApplyCount}`) instead of one joined string, so a log store (Seq and others) can filter on them.
- [x] A pending version lower than the latest applied one (a branch merged later with an older timestamp) is applied as now (`docs/llms-full.txt` Section 5.2, "There is no out of order check"). Its `Deploying ...` line shows it; no extra message.

Open questions:
- [x] Shorten the message of `DatabaseAheadOfProjectException` in the same task: the first 20 versions and `and N more`, while `Versions` keeps all of them? It is reached only after an operator mistake (deleted migration files), but the fix is only the length of the message, not a guard. Yes (maintainer, 2026-12-25).
- [x] The full list at Debug level? It costs nothing when Debug is off, but `dblive.migration` already has it. No, as proposed: the maintainer approved the two lines (2026-12-25).
- [x] The latest applied version only, or also the earliest (`1243, from 20200101000000 to 20260808104925`)? The latest only, as proposed: the maintainer approved the two lines (2026-12-25).

## Docs to update
- `docs/gettingstarted.md` ("Run App"): the sample log
- `docs/llms-full.txt` §5.2, §17 and `docs/deployment/migrations.md` ("Which migrations run"): the message of `DatabaseAheadOfProjectException`

## Done when
- [x] The log has the summary, with tests in `MigrationsDeployerTests`: no applied migrations, some applied, nothing to apply
- [x] Docs updated

## Notes
- 2026-11-26: the maintainer noticed that the line lists every version.
- For the release note: the deployment log shows a summary of the applied migrations instead of the list. Not breaking, unless a user parses the line.
- "The latest" is the highest applied version, not the one applied last: they differ after a branch with an older timestamp is merged later.

## Result
- `MigrationsDeployer` logs the number of the applied migrations with the highest version (`{AppliedCount}`, `{LatestAppliedVersion}`), or `none`, and then `Migrations to apply: {ToApplyCount}.` or `No migrations to apply.`
- `DatabaseAheadOfProjectException`: the message names the first 20 versions `and N more`. `Versions` keeps all of them.
- Tests: `MigrationsDeployerTests` (no applied migrations, some applied with a pending version lower than the latest, nothing to apply), `AppliedMigrationsValidatorTests` (20, 21 and 1243 missing versions).
