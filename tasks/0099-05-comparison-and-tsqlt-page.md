---
type: docs
priority: medium
created: 2026-10-31
---
# Comparison page and "Coming from tSQLt"

## Goal
People evaluating DbLive compare it with "Flyway / DbUp / grate for migrations + tSQLt for tests". An outside review (2026-10-31) did exactly that and found the gaps on its own. A page that states them first, in the same honest tone as the "what DbLive guarantees / what the team owns" part of `docs/database-as-service.md`, answers most of the "worse than" points before they are raised.

## Plan
- [ ] Comparison table: DbLive vs Flyway, DbUp, grate (migrations) and tSQLt (tests). Rows: install into the database (tSQLt needs CLR and its framework objects; DbLive deploys its `dblive` schema, without test objects, and needs no CLR); engines; tests as `.sql` files; rollback per test; dependency isolation (tSQLt has helpers; in DbLive plain SQL in `setup.test.sql`: `docs/unit-testing/index.md`, "Replacing dependencies"); assertions; expected errors (`expect`, 0099-03); xUnit and Testcontainers; deployment test (`[SqlDeployFact]`: the release and the breaking phase with schema checks); rollback (no undo scripts by design: the breaking phase keeps the previous release working, 0096-46); breaking phase; CLI (none, `docs/llms-full.txt` §19); maturity.
- [ ] Facts about the other tools from their current docs, not from memory; date the page.
- [ ] "Coming from tSQLt" mapping: `AssertEqualsTable` → `rows-unordered` or `rows` (see Notes); `AssertResultSetsHaveSameMetaData` → `rows-with-schema`; `AssertEmptyTable` → `empty`; `ExpectException` → `select 'error' as expect, '...' as message` (see Notes); `FakeTable` → `alter table ... nocheck constraint all`, `SpyProcedure` and `FakeFunction` → `create or alter` in `setup.test.sql` ("Replacing dependencies"); test classes (schemas) → folders with `setup.test.sql`; `tSQLt.Run` → `[SqlFact]` in Test Explorer / `dotnet test`.
- [ ] Where: `docs/comparison.md` (top level) or under `docs/features/`? Add to `mkdocs.yml` nav.

## Docs to update
- New page and `mkdocs.yml` nav
- `docs/llms-full.txt` §1 (when to use, link) and §19 (limitations that the comparison names)
- `README.md`, `docs/index.md` (link)

## Done when
- [ ] Page published, `mkdocs build --strict` passes
- [ ] Linked from README and docs home

## Notes
- 2026-11-08: moved from #96 (0096-21) to #99, decision of the maintainer: the page is mostly about tests, and its tSQLt rows follow 0099-01 and 0099-03.
- 2026-11-24: the assert becomes mandatory after 2.0.0 (`0099-12-mandatory-assert.md`). If the page is published after that, the assertions row says that every test states its check; check in the tSQLt docs what tSQLt does with a test without an assertion.
- 2026-12-23: the helpers of 0099-01 were rejected; the plan above now names the plain SQL that replaces them. State it as a difference, with its cost: a replaced procedure repeats the signature by hand.
- 2026-12-24: 0099-02 added `rows-unordered`. Check in the tSQLt docs whether `AssertEqualsTable` ignores the order of the rows; if it does, it maps to `rows-unordered`, not to `rows`.
- 2026-12-24: 0099-03 added `expect`. Mapping of tSQLt `ExpectException` (tsqlt.org, read on this day): `@ExpectedMessage` and `@ExpectedMessagePattern` → `message`, a part of the text; `@ExpectedErrorNumber` → `code`; `@ExpectedSeverity`, `@ExpectedState` and `@Message` have no counterpart. Both stand before the act. A difference: `ExpectException` without parameters passes on any error, `expect` without `message` and `code` fails and gives the line to paste. Not checked: what tSQLt does when the procedure rolls back the transaction or runs with `XACT_ABORT ON`; in DbLive such a test passes.
