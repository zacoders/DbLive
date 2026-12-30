---
type: chore
priority: medium
created: 2026-12-30
closed: 2026-12-30
---
# SQL tests of the demo projects: clear sections and comments

## Release note
None. Only comments in the SQL tests of the demo projects and of the `dotnet new` template.

## Problem
Users read the SQL tests of the demo projects to learn how to write their own. Commit `ed6fb02` gave `007.old-app-writes-are-synced.test.sql` a new layout: a visible header for Arrange, Act and Assert, and a comment on every case. The other 58 tests do not have it:

- 8 tests have no sections at all.
- 3 have an empty `-- Arrange`, and `genre_is_not_empty.sql` has `-- Assert` where Arrange belongs.
- In 15 the `select` that reads the result back stands under Act, so it looks like a part of the tested code.
- `007.new-app-writes-are-synced.test.sql` has four `-- Act:` headers, and nothing says which expected row belongs to which of them.
- 24 tests of AdventureWorks take their rows from a `setup.test.sql` and do not say so: `where BusinessEntityID = 2` comes from nowhere.

## Where
| Project | Tests | `setup.test.sql` files |
| --- | --- | --- |
| `src/Demo/DemoMSSQL` | 19, one is done | 3 |
| `src/Demo/DemoMSSQLEmpty` | 1 | |
| `src/Demo/Demo.PostgreSQL.Chinook` | 9 | 1 |
| `src/Demo/AdventureWorks/AdventureWorks.Database` | 26 | 3 |
| `src/DbLive.Templates/templates/dblive/scripts` | 4 | |

Not in this task: `example.sql` of `DbLive.Tests` and `DbLive.xunit.v3.Tests`, and SQL inside C# tests. Users do not see them.

## Fix
### The layout
The maintainer changed it on 2026-12-30, see Notes: small tests have one-line headers, and Act and Assert are one section when the act itself returns the rows. The layout as it is now: `Development.md`.

From `ed6fb02`:

```sql
/*
	What the test checks and why, when the file name does not say it.
*/

---------------------------------------------------------
-- Arrange
---------------------------------------------------------

-- why these rows are here
insert ...


---------------------------------------------------------
-- Act
---------------------------------------------------------

update ... -- changed
update ... -- removed


---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- actual
select ...

select 'rows-unordered' as assert;

-- expected
select ...
	  ( 1001, ... ) -- changed
	, ( 1004, ... ) -- not touched
```

- A header is three lines, the dashes 57 characters long, with two empty lines before it.
- One header of each kind. Several acts are one Act section with a comment on each.
- Act holds only what is tested. The `select` that reads the result back goes to Assert, under `-- actual`.
- With several cases, the act and the expected row of a case have the same words in their comments.

Not in that commit, accepted by the maintainer on 2026-12-30:

- A test of an error has Arrange, Expect, Act, with the same headers. Expect stays before Act, because nothing after the error runs.
- When the act returns the rows itself (`exec dbo.GetUser2`), it stays under Act, and Assert has only `-- expected`.
- No empty section. When another file does the work, the section has one comment that names it: `-- employee 1: setup.test.sql`, and in a migration test `-- 007.migration.sql` under Act.
- A `setup.test.sql` has no sections, all of it is Arrange. A comment at the top says what the rows are for.
- A comment says what the SQL does not: why a row is there, where a number comes from. Not `-- insert a user`.

Only comments, empty lines and the place of the headers change. File names stay: docs link to them. When a comment shows that a case is missing, as the second phone of person 1003 did in `ed6fb02`, add the case and list it under Notes.

### DemoMSSQL and DemoMSSQLEmpty
- [x] `Migrations/007.new-app-writes-are-synced.test.sql`: one Act; the `select` to Assert; a comment on each expected row. Person 1004 has two: the old phone is not primary any more, the new one is
- [x] `Migrations/007.execute-permission-is-enough.test.sql`, `007.other-columns-change-no-phone.test.sql`: the `select` to Assert
- [x] `Migrations/007.phones-moved.test.sql`: Arrange and Act name `007.setup.test.sql` and `007.migration.sql`; the expected rows say that 1001 and 1003 share a phone, and why 1002 has no row
- [x] `Code/dbo/stored-procedures/GetUser*.test.sql` (3): the headers; `GetUser.rowcount` says why it adds user 10 and asks for -999
- [x] `Code/sales/*.test.sql` (3): the headers; `AddOrder.rejects_order_over_limit` says that 9000.00 + 1000.01 is over the limit of 10000
- [x] `Code/dbo/Functions/GetFullName.test.sql`, `Tests/Common/t.select-from-new-tables.sql`: no empty Arrange
- [x] `Tests/Common/admin-must-exists.test.sql`: no empty Arrange; migration 002 adds the admin; the check with `throw` belongs to Assert
- [x] `Tests/Common/unique-user-name.test.sql`, `Tests/Orders/*.test.sql` (2): the headers
- [x] `Tests/Common/setup.test.sql`: delete it. It has only a comment that promises data, and no data
- [x] `Code/root.test.sql`, `Tests/root.test.sql`: the headers, and what they show (a test in the root of the folder) instead of `-- ...`
- [x] `DemoMSSQLEmpty/Scripts/Tests/no_user_tables.sql`: the headers

### Demo.PostgreSQL.Chinook
- [x] `Code/get_album_summary.test.sql`, `get_customer_total_spent.test.sql`, `get_top_tracks_by_genre.test.sql`: no sections today; the rows come from `20260206161536.sample-data.sql`
- [x] `Code/change_quantity.test.sql`: the comment on the lines of invoice 1 to Arrange, the `select` to Assert, and 3.96 = 3 × 0.99 + 0.99
- [x] `Code/change_quantity.rejects_zero.test.sql`, `Tests/invoice_line_needs_a_track.sql`, `Tests/media_types.sql`: the headers
- [x] `Tests/genre_is_not_empty.sql`: the wrong first header
- [x] `Migrations/20261227120000.only-missing-states-are-filled.test.sql`: as `007.phones-moved`; the expected rows repeat the comments of the setup (has a state, another country, the customer has no state)

### AdventureWorks
- [x] `Code/StoredProcedures/*.test.sql` (6): employee 1 comes from `setup.test.sql`; the `select` to Assert in the 3 that have one
- [x] `Code/Triggers/*.test.sql` (17): the same with the rows of their setup; the `select` to Assert in the 8 that have one. Expected numbers say where they come from, such as `RevisionNumber = 1`
- [x] `Code/Functions/dbo.ufnGetAccountingEndDate.test.sql`: no sections today; the date is fixed in the function
- [x] `Tests/Common/first.test.sql`: no sections today; the DDL trigger of `001.DatabaseLog.sql` writes the rows while the project is deployed
- [x] `Tests/Functions/dbo.ufnGetProductDealerPrice.test.sql`: 925.00 is the price of product 2 on that date in `setup.test.sql`; remove the commented-out alias
- [x] `Tests/Functions/setup.test.sql`: a comment at the top

### Templates
- [x] `mssql/MyDb` and `postgresql/MyDb`, 2 tests each: the headers. The comment that explains what stands before and after the assert stays, a user reads it in the first test

### Questions
Answered by the maintainer, 2026-12-30:

- [x] Are the points that are not in `ed6fb02` right? Yes.
- [x] The 4 tests of `dotnet new dblive` too? Yes, a user starts from them.
- [x] Do the samples in the docs keep the short `-- Arrange`? Yes, they are 5 to 10 lines long, and `docs/llms/writing-tests.txt` has little room left under its limit of 30 000 characters. Only the `select` moves from Act to Assert, as listed below.
- [x] Delete `DemoMSSQL/Scripts/Tests/Common/setup.test.sql`? Yes, `Tests/Orders` shows a setup with rows.

## Docs to update
- `docs/unit-testing/index.md`: "Anatomy of a test" says what belongs to which section; "Several result sets in one test" has the `select`s under Act (SQL Server and PostgreSQL)
- `docs/llms/rename-column.txt` §18.5: `003.old-and-new-app-are-synced.test.sql` has two Act headers and the `select` under Act (SQL Server and PostgreSQL). 1029 changes this recipe too
- `Development.md`: the layout, for new tests of the demo projects. 1034 and 1039 add some

## Done when
- [x] The questions are answered
- [x] All tests listed above have the layout
- [x] Without comments and white space every changed file is the same as before, except for the cases listed under Notes
- [x] The tests of the demo projects pass: DemoMSSQL (xUnit and MSTest), Chinook, AdventureWorks. `package-tests.cs` passes for the templates
- [x] The release note names the tests of the templates: only that their comments changed
- [x] Docs updated, `dotnet run .github/scripts/llms-docs.cs` passes

## Notes
- 2026-12-30: found on the way: `get_top_tracks_by_genre` of Chinook does not return the top tracks, and its test expects that. It is 1041, which changes the expected rows of the test.
- **2026-12-30, decision of the maintainer: headers of three lines only in a test whose sections have many lines and comments.** In a small test, such as `GetUser.rowcount.test.sql`, they make it harder to read: `-- Arrange`, `-- Act`, `-- Assert` are enough there. All tests had the large headers first. Now 6 have them, chosen by the maintainer: `GetOrdersByStatus` and the 5 tests of migration 007. The small tests also have no bare `-- Actual` and `-- Expected`, and no comment that repeats the SQL.
- **2026-12-30, decision of the maintainer: one section `Act / Assert` when the act itself returns the rows to check.** The header between them separated the actual rows from the expected ones. 17 tests of the demo projects, the 2 tests of the template that call a procedure or a function, and the samples in `README.md` and `docs/`. Where the act changes rows and a `select` reads them back, and in the tests of an error, the sections stay separate.
- 2026-12-30: the large tests have the labels `-- Actual` and `-- Expected`, with a capital letter, as the maintainer wrote them.
- 2026-12-30: no test got a new case, and no comment showed that one is missing. Verified with a script: without comments and white space all changed files are the same as before, but `007.execute-permission-is-enough.test.sql`, where the maintainer put the text of the procedure on several lines, and the deleted `Tests/Common/setup.test.sql` had no SQL. The script also checked the headers of the 55 tests of the demo projects.
- 2026-12-30: where the rows come from a deployment that is itself the tested thing, Act names it and the `select` is under Assert, as in a migration test: `admin-must-exists`, `no_user_tables`, `first.test.sql` of AdventureWorks. The tests of the sample data of Chinook (`genre_is_not_empty`, `media_types`) keep the `select` under Act, with the file of the data under Arrange.
- 2026-12-30: `20261227120000.setup.test.sql` of Chinook got a comment on invoice 1001, the only row without one, so that the expected row can repeat it.
- 2026-12-30: a run of `DbLive.MSSQL.Tests` at the same time as `package-tests.cs` failed at the start of its container (`No such container`), before any test. Alone all its tests pass.

## Result
- The 55 SQL tests of the demo projects have the sections in the right place and comments that say where the rows and the numbers come from: 6 large ones with the headers of `ed6fb02`, 49 small ones with one-line headers. In 17 of them Act and Assert are one section. Two `setup.test.sql` files got comments (AdventureWorks `Tests/Functions`, Chinook migration 20261227120000). `DemoMSSQL/Scripts/Tests/Common/setup.test.sql` is deleted.
- Template: `dbo.GetUser.test.sql` and `get_user.test.sql` have the section `Act / Assert`. The two tests of an error are as before.
- Docs: in `docs/unit-testing/index.md` "Anatomy of a test", "Rows in any order" and "Several result sets in one test"; the sample tests in `README.md`, `docs/unit-testing/stored-proc-and-unit-test.md` and `docs/llms/writing-tests.txt` §8.4; the synced test of both recipes in `docs/llms/rename-column.txt` §18.5; the layout in `Development.md` ("SQL tests of the demo projects").
- Tests: `DemoMSSQL.Tests` (21), `DemoMSSQL.MSTest.Tests` (20), `Demo.PostgreSQL.Chinook.Tests` (11), `AdventureWorks.Tests` (27), `DbLive.Tests`, `DbLive.xunit.v3.Tests`, `DbLive.MSSQL.Tests`, `package-tests.cs` and `llms-docs.cs` pass.
