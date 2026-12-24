---
type: feature
priority: medium
created: 2026-12-24
---
# A failed test does not show the actual rows when their number is wrong

## Problem
When the number of rows is wrong, the message gives only the numbers. Verified on SQL Server 2025 and PostgreSQL 18, a test whose act returns three rows and expects one:

```
Expected 1 row(s), but 3 received.
```

It does not say which rows came, so whoever fixes the test, now mostly an LLM, has to change it to see them and run it again. The same with `row-count=N`, `empty` and `single-row`, and with a wrong number of result sets: `Expected 2 result set(s), but 1 received.` does not say which ones came. When the numbers are equal and a value differs, the message does show the values.

## Where
`src/DbLive/Deployers/Testing/UnitTestResultChecker.cs`: `ValidateTestResult` (`row-count`), `CompareResultSets` (the number of result sets), `CompareResults` (the number of rows). `PrintRows` and `MaxRowsInMessage` (10) already print rows for `rows-unordered`.

## Fix
The first line of each message stays as it is. After it:

- A wrong number of rows in `rows`, `rows-with-schema`, `row-count=N`, `empty`, `single-row`: the columns and the first 10 actual rows, then `... and N more`.
  ```
  Expected 1 row(s), but 3 received.
  Columns: CustomerId,Status
  Actual rows:
  [Row 1]> 1, "New"
  [Row 2]> 2, "Paid"
  [Row 3]> 3, "New"
  ```
- The same in `rows-unordered` and `rows-with-schema-unordered`: the expected rows that were not found and the actual rows that were not expected, as they print now when only the values differ.
- A wrong number of result sets: one line per actual result set, with its number, its columns and its number of rows. It shows the extra one, for example from `update ... output` in the Arrange part.
- A value that can be written neither as JSON nor as text (`RowValueText`) must not replace the message about the number of rows: print a placeholder for it.

Open questions:
- [ ] Cut long values (`nvarchar(max)`, `varbinary(max)`) in these lists? Ten rows of documents make the message unreadable.
- [ ] `rows` with equal numbers of rows prints only the first row that differs. Print the first 10 of them too?

## Docs to update
- `docs/llms-full.txt` §8.3 ("Counts are checked before values")
- `docs/unit-testing/index.md` ("Assertions")

## Done when
- [ ] The messages show the actual rows and result sets, with unit tests
- [ ] The tests that compare the whole message updated (`UnitTestResultChecker*Tests.cs` in `src/DbLive.Tests/Testing`)
- [ ] Docs updated

## Notes
- 2026-12-24: found while an agent went through the testing features as a user (chat with the maintainer). The maintainer agreed to add the task.
- `RunAllTestsAsync` can run on a database that is already deployed, such as QA. Its log then gets up to 10 rows of a failed `empty` test. `rows` already prints values of rows there, so it is not a new kind of output.
