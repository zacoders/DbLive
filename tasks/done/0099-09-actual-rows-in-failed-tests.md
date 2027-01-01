---
type: feature
priority: medium
created: 2026-12-24
closed: 2026-12-24
---
# A failed test does not say in one run everything needed to fix it

## Release note
**A failed SQL test shows in one run what is needed to fix it.** Before, a wrong number of rows gave only the two numbers, and `rows` printed the first row that differs, without the name of the column.

```
Data for one or more rows does not match: 2 of 3 rows.
[Row 2] Status: expected "Paid", actual "Cancelled"
[Row 3] Amount: expected 150 (int), actual 150.00 (decimal(10, 2)); Note: expected null, actual "x"
```

- `rows` and `rows-with-schema` name every column that differs, in the first 10 rows that differ, with the SQL types when they are the difference. When a missing row has shifted the others, they list the missing and the extra rows instead.
- A wrong number of rows: `rows` and its variants list the missing and the extra rows; `row-count=N`, `empty` and `single-row` the rows that came. `rows` and `rows-with-schema` also say when the other rows are in another order.
- A wrong number of result sets lists the ones that came, with their columns.
- Other columns than expected: the actual rows too.
- Several expected result sets: all that fail, not only the first one.
- A long text: the place of the first difference and the text around it.

What passes and what fails does not change. Nothing to change on your side, unless a C# test of yours compares the text of these messages.

## Problem
The one who fixes a failed test is now mostly an LLM. It reads the test file anyway; what costs it time is one more cycle of changing the test, building and running. One run must give every fact needed to find the cause. Today it does not:

1. **A wrong number of rows gives only the numbers.** Verified on SQL Server 2025 and PostgreSQL 18, a test whose act returns three rows and expects one:
   ```
   Expected 1 row(s), but 3 received.
   ```
   The same with `row-count=N`, `empty` and `single-row`. With `empty` the rows that came are the answer itself.
2. **A wrong number of result sets does not say which ones came**: `Expected 2 result set(s), but 1 received.`, and with `row-count=N`, `empty` and `single-row` `Only one result set is expected, but multiple received.`
3. **Only the first difference is shown.** `rows` prints the first row that differs, and with several expected result sets the comparison stops at the first one that fails. One `rows` with several result sets is the way to check several tables in one test (`rejected/0099-04-several-assertions-per-test.md`).
4. **The column that differs is not named.** The message prints the two rows as values separated by commas; in a row of 15 columns an LLM easily counts to the wrong one.
5. **A difference of types is not named.** `150` against `150.00` is an `int` against a `decimal(10,2)`, not another amount.
6. **A small difference in a long text is hard to find.** An LLM is bad at finding one other letter in two texts of 3000 characters.

## Where
`src/DbLive/Deployers/Testing/UnitTestResultChecker.cs`:
- `ValidateTestResult`: `row-count=N` (`empty` and `single-row` are row counts too), the number of rows and of result sets
- `CompareResultSets`: the number of result sets, the stop at the first one that fails
- `CompareResults`: the number of rows, and `CompareColumns`, whose message has no rows
- `CompareRowsInOrder`: the first row only, no column names. It gets the rows as texts; the types need the values
- `CompareRowsInAnyOrder`, `RowsWithoutPair`, `PrintRows`, `MaxRowsInMessage` (10): already list the rows without a pair for `rows-unordered`

## Fix
The rows are in memory already, only the messages change. What passes and what fails stays as it is.

**`rows`, `rows-with-schema`, the same number of rows.** One line per row that differs, the first 10, then `... and N more`. A line names each column that differs:
```
Data for one or more rows does not match: 2 of 3 rows.
[Row 2] Status: expected "Paid", actual "Cancelled"
[Row 3] Amount: expected 150 (int), actual 150.00 (decimal(10,2)); Note: expected null, actual "x"
```
- The SQL types are printed only when the .NET types of the two values differ and neither is NULL. The column types alone would be noise: the literal `'Paid'` is `varchar(4)` and the column `nvarchar(20)` in almost every test.
- A column without a name, or with a name that occurs twice, gets its number.
- The same rows in another order: only the first row that differs, then the hint that names the unordered assert, as now.
- Fewer rows without a pair than rows that differ by position (maintainer, 2026-12-24): the rows without a pair instead of the lines by column. `A,B,C,D` expected and `B,C,D,E` received differ in all four rows by position, but only `A` is missing and only `E` is extra. The first line gives both numbers, so that a wrong order of the other rows is not hidden:
  ```
  Data for one or more rows does not match: 4 of 4 rows by position, 1 in any order.
  Columns: Code: varchar(10)
  Expected rows not found: 1
  [Row 1]> "A"
  Actual rows not expected: 1
  [Row 4]> "E"
  ```

**Any `rows*`, other columns** (maintainer, 2026-12-24). After the columns, the first 10 actual rows, so that a wrong value is seen in the same run; `Actual rows: none` when there are none:
```
Columns does not match:
Expected columns: CustomerId: int, Status: nvarchar(20)
Actual columns:   CustomerId: int, State: nvarchar(20)
Actual rows:
[Row 1]> 1, "New"
```

**Any `rows*`, another number of rows.** The first line as now, then the rows without a pair, as `rows-unordered` prints them. Not the first 10 actual rows: with 49 rows expected and 50 received they can all be right, and the extra one is not seen.
```
Expected 2 row(s), but 3 received.
Columns: CustomerId: int,Status: nvarchar(20)
Expected rows not found: 1
[Row 2]> 2, "Paid"
Actual rows not expected: 2
[Row 2]> 2, "Cancelled"
[Row 3]> 3, "New"
```
A list without rows is left out.

**`row-count=N`, `empty`, `single-row`, another number of rows.** There are no expected rows, so the first 10 actual ones:
```
Expected 0 row(s), but 2 received.
Columns: CustomerId: int,Status: nvarchar(20)
Actual rows:
[Row 1]> 1, "New"
[Row 2]> 2, "Paid"
```

**A wrong number of result sets**, both messages of point 2. One line per actual result set; it shows the extra one, for example from `update ... output` in the Arrange part:
```
Expected 1 result set(s), but 2 received.
Actual result sets:
[Result set 1] 1 row(s), columns: OrderId: int
[Result set 2] 3 row(s), columns: CustomerId: int,Status: nvarchar(20)
```

**Several expected result sets.** All that fail, each under its `Result set N:`.

**Long values** (more than 200 characters of the printed text):
- A pair of values of one column: the position of the first difference and the text around it, of both sides.
  ```
  [Row 1] Body: differs from character 1532
    expected (3000 characters): ..."amount is 150 EUR, to be"...
    actual (3000 characters):   ..."amount is 150 USD, to be"...
  ```
- `Actual rows:` of `row-count=N`, `empty`, `single-row` and of other columns: the first 200 characters and the length.
- `Expected rows not found` and `Actual rows not expected`: whole, as now. A cut could hide the only difference between two rows.

**A value that can be written neither as JSON nor as text** (`RowValueText`) must not replace the message about the number of rows. In `rows*` the message `Cannot compare the ...` comes after the first line instead of the lists; in `Actual rows:` a placeholder with the type stands for the value.

### Not to do
- No ready `select` with the actual rows to paste as the expected ones. It invites an agent to fit the test to broken code. The message gives facts and does not advise to change what is expected.
- No setting for more output: turning it on is the second run that this task removes.
- No larger limit than 10 rows. The text comes twice in the output of a failed test: `RunTestAsync` writes it with `writeLine`, and `Assert.True` fails with it.

## Docs to update
- `docs/llms-full.txt` §8.3 (value comparison, the messages of `rows` and `rows-unordered`, "Counts are checked before values"), §17 (the rows about failed tests)
- `docs/unit-testing/index.md` ("Rows in any order", "How values are compared", the note "`rows` compares all actual output")
- `docs/unit-testing/stored-proc-and-unit-test.md` ("Break the procedure" shows the whole message)

## Done when
- [x] A wrong number of rows shows the rows, for `rows*` and for `row-count=N`, `empty`, `single-row`
- [x] A wrong number of result sets lists the ones that came, in both messages
- [x] `rows` shows up to 10 rows that differ, by column, with the types when they matter; shifted rows as the rows without a pair
- [x] `Columns does not match` shows the actual rows
- [x] All expected result sets that fail are shown
- [x] Long values: the place of the difference, a cut in `Actual rows:`
- [x] Unit tests of each message; the tests that compare whole messages updated: `UnitTestResultChecker*Tests.cs` in `src/DbLive.Tests/Testing`, `SqlTestResultSetTests.cs` in `src/DbLive.MSSQL.Tests` and `src/DbLive.PostgreSQL.Tests`
- [x] Docs updated

## Notes
- 2026-12-24: found while an agent went through the testing features as a user (chat with the maintainer). The maintainer agreed to add the task.
- 2026-12-24: the maintainer widened the task: these messages are for AI agents, so that they fix tests faster. Before, it was only about the actual rows when their number is wrong. The formats above were agreed in that chat; the rule for printing types and the cut in `Actual rows:` were added while writing them down.
- 2026-12-24: decisions of the maintainer on the two questions left: shifted rows are printed as the rows without a pair when these are fewer than the rows that differ by position, and `Columns does not match` prints the first 10 actual rows.
- If it has to be smaller, leave out the long values first: they are the rarest case.
- `RunAllTestsAsync` can run on a database that is already deployed, such as QA. Its log then gets up to 10 rows of a failed `empty` test. `rows` already prints values of rows there, so it is not a new kind of output.
- 2026-12-24, found while implementing: two .NET types can have one SQL type name (PostgreSQL reads `integer[]` as `int[]`, and as `int?[]` when an element is NULL; `sql_variant`). `expected [1,2] (integer[]), actual [1,null] (integer[])` says nothing, so the types are printed only when their names differ too.
- 2026-12-24, details the formats above left open: a long value in a row with other differences gets lines of its own, after the line of the short ones, with the same `[Row N]`; the position and the length of a string are those of the string, as `substring` counts them, not of its JSON with quotes and escapes; 40 characters are printed on each side of the difference; a long value against NULL is cut, as in `Actual rows:`; the list of result sets stops after 10 too; `row-count=N` with 0 rows received prints only its first line.
- 2026-12-24, decision of the maintainer: when `rows` or `rows-with-schema` lists the rows without a pair and the other rows are in another order too, the message ends with `The other rows are the same, in another order. ...`, with the hint that names the unordered assert. Otherwise only the next run would show it, and `4 of 4 rows by position, 1 in any order` would not tell a shift from a wrong order. Rows that one side has more often than the other are left out of this check: of the expected `A, B, A` and the actual `B, A` any `A` can be the missing one, and without the first one the order is right. So the line is never wrong; another order of such rows alone stays unnoticed.

## Result
- `ResultSetText` (new, `src/DbLive/Deployers/Testing`) writes the lines of rows, values and result sets; `UnitTestResultChecker` compares and chooses what to show. What passes and what fails did not change.
- `SqlColumn.HasName`: one place for "a column without a name" (`""`, `?column?`), used by the hints of the assert and of `expect` too.
- Tests: `UnitTestResultCheckerFailureMessageTests` (new) has each message; `SqlTestResultSetTests.Failed_test_shows_the_rows_and_result_sets_that_came` checks four of them on SQL Server; the tests that compare whole messages updated, also on PostgreSQL.
- Docs: "The message of a failed test" in `docs/llms-full.txt` §8.3, "What a failed test shows" in `docs/unit-testing/index.md`.
