---
type: docs
priority: medium
created: 2026-12-27
---
# Make the reference about SQL tests shorter

## Problem
Found while working on 1004.

Section 8 of the reference for AI agents grew from 29 to 63 KB in a month. 1004 split it over three files without a change of the text. `docs/llms/writing-tests.txt` has 37 148 of 39 000 characters, so the next feature of the tests does not fit. An agent opens this file for every test it writes.

Most of Section 8.3 is about rare cases: how each type of PostgreSQL is compared, how long values are printed. An everyday test needs the assert values, `expect` and an example.

The shell tool of Claude Code cuts its output at about 30 000 characters: in the trial of 1004 an agent that printed a file of this size with a command got it in two parts, and another time did not see the end of `deployment.txt`.

## Fix
- [ ] The everyday part first in `writing-tests.txt`; the rare cases in a file of their own, which an agent opens when a comparison does something it does not expect
- [ ] Nothing said twice in 8.2, 8.3 and 17.2
- [ ] Is 30 000 characters a better limit for all files than 39 000? Longer than that today: `deployment.txt` (31 723) and `writing-tests.txt` (37 148)

## Docs to update
- `docs/llms/writing-tests.txt`, `docs/llms/running-tests.txt`, `docs/llms/test-failures.txt`, `docs/llms.txt`

## Done when
- [ ] `writing-tests.txt` has less than 30 000 characters, and no fact is lost
- [ ] `dotnet run .github/scripts/llms-docs.cs` passes
