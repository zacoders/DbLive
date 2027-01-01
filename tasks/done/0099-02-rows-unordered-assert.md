---
type: feature
priority: medium
created: 2026-10-31
closed: 2026-12-24
---
# Assertion that compares rows in any order

## Release note
SQL tests have two new asserts, `rows-unordered` and `rows-with-schema-unordered`: like `rows` and `rows-with-schema`, but the rows of a result set may come in any order. Use them for a procedure or query without `order by`. A row expected twice must come twice. When `rows` or `rows-with-schema` fails only because of the order, the message now says so and names the new assert. Nothing to change on your side.

## Problem
`rows` compares rows by position, so row order matters (`docs/llms-full.txt` §8.3). The docs say "use `order by` in the act", but when the act is `exec dbo.GetOrders`, the test cannot add `order by`: it has to capture the output first (`insert into #t exec ...; select * from #t order by ...`), which is noise in every such test. Procedures whose contract does not promise an order are common.

## Where
`src/DbLive/Deployers/Testing/UnitTestResultChecker.cs`, `AssertType.cs`, `AssertTypeExtensions.cs`

## Fix
New assert values that compare each result set as a multiset of rows: same columns, same row count, and every row matched once.
- [x] Names: `rows-unordered` and `rows-with-schema-unordered` (maintainer, 2026-12-24).
- [x] Failure message: list the expected rows not found and the actual rows left over (first N of each).
- [x] Same value comparison as `rows` (JSON representation), same count checks first.

## Docs to update
- `docs/llms-full.txt` §8.3 (table and value comparison), §8.4 (example)
- `docs/unit-testing/index.md` ("Assertions", "How values are compared": "Row order matters")
- `README.md` (assertions table)
- `docs/llms.txt` (list of assert values), `docs/examples/index.md` (the demo test)

## Done when
- [x] Implemented with unit tests (same rows in another order, duplicates, missing and extra rows)
- [x] A demo test uses it on SQL Server and PostgreSQL
- [x] Docs updated

## Notes
- 2026-11-03: moved from #96 (0096-23) to #99.
- 2026-12-24, verified on SQL Server 2025: a procedure without `order by` returned its rows as 1, 2, 3, and as 3, 2, 1 after `create index`. The test then fails although the procedure is right.
- 2026-12-24, verified on SQL Server 2025: `insert into #t exec ...` costs more than noise. The names and types of the columns are lost, and it fails when the procedure itself uses `insert ... exec` (Msg 8164), returns a second result set with other columns (Msg 213) or runs `rollback` (Msg 3915). On PostgreSQL the act can sort: `select * from f() order by id`.
- Not done: `rows` that ignores the order (tests that check an `order by` would silently stop checking it); a second column of the assert result set as a modifier (other columns of it are ignored, so a misspelled one would go unnoticed).

## Result
- `UnitTestResultChecker`: the rows of both sides are written as text first, then compared by position or as a multiset. A failed unordered assert lists the expected rows not found and the actual rows not expected, the first 10 of each.
- `rows` and `rows-with-schema` pass and fail as before. When the rows are the same in another order, the message ends with a hint that names the unordered assert. A value that cannot be compared is now reported before a difference in an earlier row: all rows are written before the comparison.
- Tests: `UnitTestResultCheckerRowsUnorderedTests`; demo tests `Code/sales/GetOrdersByStatus.test.sql` in DemoMSSQL (with the new procedure `sales.GetOrdersByStatus`) and `Tests/media_types.sql` in Demo.PostgreSQL.Chinook.
