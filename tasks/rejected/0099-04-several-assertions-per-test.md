---
type: feature
priority: low
created: 2026-10-31
rejected: 2026-12-24
---
# Several assertions in one test

## Rejected
Rejected by the maintainer on 2026-12-24: no new syntax, because one `rows` already does it. It compares as many actual result sets as there are expected ones, by position, so one test checks what a procedure returns and what it wrote to several tables. The Problem below is wrong about that. Verified on SQL Server 2025 and PostgreSQL 18 with a procedure that returns a row and writes to two tables: three actual and three expected result sets, one assert.

An empty result set among them is expected with `select 0 as OrderId where 1 = 0` (verified on both, also that the test fails when a row comes). A failed test names the result set: `Result set 2: ...`.

What is lost: all result sets of a test have the same kind of assertion, for example not `rows-unordered` for one and `rows` for another. Two tests with a shared `setup.test.sql` do that.

The docs have no example of it: `0099-11-testing-recipes-missing-in-docs.md`.

## Problem
A test may have one assert result set; a second one fails the test (`docs/llms-full.txt` §8.3). To check both what a procedure returns and what it wrote to a table, a user writes two tests with the same arrange, or replaces one assertion with `throw`.

## Fix
Open questions first:
- [ ] Boundaries: in `[actual 1] assert 1 [expected 1] [actual 2] assert 2 [expected 2]` it is not clear where expected 1 ends and actual 2 begins. Options: an end marker (`select assert = 'end'`), a count in the assert (`rows:2`), or "expected takes as many result sets as actual".
- [ ] Failure message: name the failed assertion by its position.
- [ ] Is it worth the extra syntax, compared with two tests sharing `setup.test.sql`?

## Where
`src/DbLive/Deployers/Testing/UnitTestResultChecker.cs`

## Docs to update
- `docs/llms-full.txt` §8.3, §8.4
- `docs/unit-testing/index.md` ("Assertions")

## Done when
- [ ] Decision taken
- [ ] Implemented with unit tests, or the decision not to recorded in Notes

## Notes
- 2026-11-03: moved from #96 (0096-28) to #99.
