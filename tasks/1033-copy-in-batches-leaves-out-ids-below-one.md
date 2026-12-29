---
type: docs
priority: low
created: 2026-12-29
---
# Docs: the copy in batches leaves out rows with an id of 0 or less

## Problem
Found by the code review of 2026-12-29 before the release of 3.0.0. The loop was there before this branch.

`008.migration.sql` of `docs/deployment/zero-downtime.md` starts with `declare @PersonId int = 0` and reads `PersonId > @PersonId`. Verified on SQL Server 2025 with the loop of the page and persons with the ids -1, 0 and 1, all with a phone: only person 1 gets a row in `dbo.PersonPhones`. The migration succeeds, and `008.breaking.sql` then drops the phones of the other two.

Such ids are real: an identity that starts at the smallest `int` to have twice the range, or a system row with the id 0 or -1.

## Where
`docs/deployment/zero-downtime.md:147`

## Fix
Start from the smallest id, as `docs/llms/rename-column.txt:87` does: `min(PersonId)`, then `PersonId >= @FromId`.

## Docs to update
- `docs/deployment/zero-downtime.md`, step 1

## Done when
- [ ] The loop of the page copies persons with the ids -1, 0 and 1, more rows than one batch, and an empty table
- [ ] Docs updated

## Notes
- The check of 1032 would find such a loss before the drop.
