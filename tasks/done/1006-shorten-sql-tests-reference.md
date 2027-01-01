---
type: docs
priority: medium
created: 2026-12-27
closed: 2026-12-27
---
# Make the reference about SQL tests shorter

## Release note
None. The files of the reference for AI agents are new in this release (1004); this task only makes two of them shorter.

## Problem
Found while working on 1004.

Section 8 of the reference for AI agents grew from 29 to 63 KB in a month. 1004 split it over three files without a change of the text. `docs/llms/writing-tests.txt` has 37 148 of 39 000 characters, so the next feature of the tests does not fit. An agent opens this file for every test it writes.

Most of Section 8.3 is about rare cases: how each type of PostgreSQL is compared, how long values are printed. An everyday test needs the assert values, `expect` and an example.

The shell tool of Claude Code cuts its output at about 30 000 characters: in the trial of 1004 an agent that printed a file of this size with a command got it in two parts, and another time did not see the end of `deployment.txt`.

## Fix
- [x] Make `writing-tests.txt` shorter in place, the everyday part of 8.3 before the rare cases. No file of their own for the rare cases (maintainer, 2026-12-27, see Notes)
- [x] Nothing said twice inside one file. The same fact in 8.2 or 8.3 and in 17.2 is fine: 17.2 is a table to look up a message, and an agent may open only that file (maintainer, 2026-12-27)
- [x] Is 30 000 characters a better limit for all files than 39 000? Longer than that today: `deployment.txt` (31 723) and `writing-tests.txt` (37 148). Yes, and `deployment.txt` is made shorter in this task (maintainer, 2026-12-27)

## Docs to update
- `Development.md` ("Documentation", "After a release") and `docs/ai-agents.md`: the limit, the longest file
- `docs/llms/deployment.txt`
- `docs/llms/writing-tests.txt`, `docs/llms/running-tests.txt`, `docs/llms/test-failures.txt`, `docs/llms.txt`

## Done when
- [x] `writing-tests.txt` has less than 30 000 characters, and no fact is lost
- [x] No file of the reference has more than 30 000 characters, and the check in CI has that limit
- [x] `dotnet run .github/scripts/llms-docs.cs` passes

## Notes
- 2026-12-27, maintainer: the text has a lot of padding, so correct it in place instead of moving parts to another file.
- 2026-12-27: 8.1 and 8.3 rewritten, one bullet of 8.5 made shorter, 8.4 not changed: 37 168 → 27 749 characters. The values that a provider cannot read are a table now; before, `NaN`, `interval` and `decimal` were explained twice.
- 2026-12-27: left out on purpose, after a comparison of every code span of the old and the new text: the full texts of messages that 17.1 and 17.2 have or that say themselves what to do (`Please use row-count=[Number] ...`, `No expected result set after the 'assert' result set.`), most examples of the output of a failed test, the .NET types behind a value (`DateOnly`, `TimeSpan`), the error of Npgsql for an array with a NULL element, which DbLive reads, and the Npgsql versions after 10.0.1 that read arrays with `PerInstance` (17.2 has "10.0.2 or later").
- 2026-12-27: the limit, verified: the shell tool of Claude Code replaced an output of 30 100 characters with its first 2 KB.
- 2026-12-27: `deployment.txt`, 31 743 → 25 427 characters: Section 10 rewritten, 12.1 and 18.8 made shorter, the steps of Section 12 not changed. The list of the scripts without a transaction and the exceptions around `DbLiveSqlException` were there three or four times, and are there once now. Left out: how the check of an open block works on PostgreSQL (`pg_current_xact_id_if_assigned()`), the rest of the messages that 17.1 explains, `classid` and `objid` of the lock outside the query that uses them.
- 2026-12-27: the longest file is now `code.txt`, 29 198 characters: the next change of Section 6 or 7 has to make it shorter first.

## Result
Docs and the check of their length, no change in DbLive.
- `docs/llms/writing-tests.txt`: 37 168 → 27 749 characters, the everyday part of Section 8.3 before the rare cases.
- `docs/llms/deployment.txt`: 31 743 → 25 427 characters.
- The limit for a file of the reference is 30 000 characters instead of 39 000: `.github/scripts/llms-docs.cs`, `Development.md`, `docs/ai-agents.md`.
- Some facts were left out on purpose; Notes list them. The maintainer accepted that as "no fact is lost" in Done when (2026-12-27).
