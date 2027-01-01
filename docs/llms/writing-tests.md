# DbLive: writing SQL tests

> One file of the DbLive reference for AI agents. Read https://zacoders.github.io/DbLive/llms.txt first: it has the hard rules ("rule 14") and says when to open which file.
> Sections by file, `https://zacoders.github.io/DbLive/llms/<file>`: `code.md` 6, 7, 18.6; `csharp-api.md` 11.1, 11.2, 11.3, 11.4, 11.5; `database.md` 15, 16; `deployment.md` 10, 12, 18.8; `docker-image.md` 19; `exceptions.md` 17.1; `files-and-settings.md` 4, 9; `migrations.md` 5, 8.6, 18.3, 18.4, 18.7, 18.9; `project.md` 2, 3, 14, 18.1, 18.2, 18.10, 18.11; `rename-column.md` 18.5; `running-tests.md` 8.2; `test-failures.md` 17.2; `test-frameworks.md` 11.6, 13, 18.12; `writing-tests.md` 8.1, 8.3, 8.4, 8.5.

### 8.1 Discovery

- `Tests/` and all of its subfolders: every `*.sql` except `setup.test.sql` is a test. Names do not matter.
- `Code/` and all of its subfolders: only `*.test.sql`, except `setup.test.sql`. Put `GetUser.test.sql` next to `GetUser.sql`, at least one test per code object that calls it (a view: select from it; a trigger: a statement that fires it). Several tests of one object: `<object>.<case>.test.sql`, such as `AddOrder.rejects-zero.test.sql`.
- Without such a test the deployment and the deployment test (Section 13.3) pass, and the first call fails in production (rule 23). SQL Server creates a procedure that reads a missing table without a message, and one that calls a missing procedure with only a warning; PostgreSQL creates a `plpgsql` function that reads a missing table or column (all verified; the body of a `language sql` function is checked when it is created). The simplest test finds it: run the object, then `select 'no-error' as assert;` (verified on both servers: `Invalid object name 'dbo.Orders'.`, `42P01: relation "orders" does not exist`).
- SQL Server, one more test for the whole project: copy [code-compiles.test.sql](https://raw.githubusercontent.com/zacoders/DbLive/main/src/Demo/DemoMSSQL/Scripts/Tests/code-compiles.test.sql) into `Tests/`. It compiles every procedure, function, view and trigger again with `sp_refreshsqlmodule` and lists those that name a missing column, such as one that a breaking script dropped, also in a branch that no test runs (verified). It does not replace the tests that call the objects: it does not find a missing table, function or procedure that a procedure names, dynamic SQL, wrong parameters of a called procedure, or a missing column next to a temporary table or in a function that a table uses. PostgreSQL would need the extension `plpgsql_check`, which the image `postgres:18` does not have.
- `setup.test.sql` in a folder (in `Tests/` or `Code/`) runs before **each** test in that same folder, in the same transaction. It is not inherited by subfolders. Its result sets are ignored, an `assert` or `expect` too.
- `Migrations/` and all of its subfolders: `<version>.<name>.test.sql` is a test of a migration. It does not run as the sections 8.2 to 8.5 say: Section 8.6.
- A test is identified by its relative path, ignoring case (for example `Tests/Orders/select-order.test.sql`).
- A test in `Code/` under another name (`GetUser.tests.sql`, `test.GetUser.sql`) is an error (Section 4.1). `get_user_test.sql` and `GetUserTests.sql` are code objects: they run as code, and the next rule finds them.
- **A deployed script that is a SQL test stops the deployment.** A code file, a migration, a breaking script of either folder, a BeforeDeploy or an AfterDeploy script fails when it returns a result set whose first column is `assert` or `expect` (case does not matter): `The script is a SQL test: ...` (Section 17.1), a `DbLiveSqlException` inside the exception that names the file. Its inner exception is the error that the script raised after that result set, if any: for a test with `expect`, the one it expects.
  - The script runs to its end first. In a transaction of DbLive nothing of it stays. Without one (BeforeDeploy and AfterDeploy and the breaking scripts of the Code folder without `Deployment`, `None`, a SQL Server code file with In-Memory OLTP DDL) what it committed stays. A migration is not marked `applied`, and a code file is not retried.
  - `[SqlFact]` and `[SqlDeployFact]` deploy first, so the first `dotnet test` finds such a file, before the release.
  - Not found: a test that fails before its assert, for example without the rows of its `setup.test.sql` (the deployment fails with that error); a test without `assert` and `expect`; test data under a wrong name; a column `assert` that a called procedure or function names. DbLive looks at the result sets of a script (on SQL Server of a `GO` batch) only when its text has the word `assert` or `expect`.
  - The word in a comment, in another column or in the body of a procedure that the script creates is fine. On SQL Server, when a batch with the word fails after a result set, the message has only the first error.

### 8.3 Assertions: exact semantics

One result set of the test is the **assert result set**: its first column is named `assert` (case-insensitive), and its first row holds the assert value. The result sets before it are **actual**, those after it are **expected**:

```
[actual result sets ...]   select ... assert ...   [expected result sets ...]
```

- Every test has exactly one; a test of an error has an `expect` result set instead (below). A test with neither fails, also an empty file and a script that ends before its assert (`return` on SQL Server). So does a second assert, and an assert result set without rows.
- The column has to be the first one and to have the name: `select 'rows'`, `select 'rows' as asstert` and `select count(*) as n, 'row-count=3' as assert` are no asserts. `The test has no assert result set. ...` then names the column that looks like one: `assert` in another place, or a first column with an assert value under another name. PostgreSQL names a column without an alias after its type, function or keyword (`'rows'::text` → `text`, `lower('ROWS')` → `lower`, `case`), and a bare literal `?column?`. The hint can be wrong: the act may return such a value itself, for example a status `empty`. The same goes for `expect`.
- Statements that return no result set (insert, update without `output`, `set`, `declare`) are ignored.
- Every result set before the assert is actual, also the output of the Arrange part (`update ... output`, a `select` for debugging). Remove it, or move it into `setup.test.sql`. On PostgreSQL a function called with `select`, also a `void` one, returns a row: after `select add_user('x');` `rows`, `row-count=N`, `empty` and `single-row` fail with one result set too many, and `has-rows` checks that row and passes whatever the act returns (verified). Call it with `perform`: `do $$ begin perform add_user('x'); end $$;`, or in `setup.test.sql`.
- Custom checks: raise an error, and end the test with `select 'no-error' as assert;`, which checks nothing by itself. SQL Server: `throw 50000, 'message', 0;`. PostgreSQL: `do $$ begin if (select count(*) from users) = 0 then raise exception 'message'; end if; end $$;`. Not for an expected error: use `expect` (below).

| Assert value | Passes when |
|---|---|
| `rows` | There are as many actual result sets as expected ones (at least one), and each pair, by position, has the same columns (names compared character by character, case-sensitive; same order), the same number of rows and equal values in row 1, row 2 and so on. |
| `rows-with-schema` | Like `rows`, and the SQL types of the columns are equal too, with length and precision: `nvarchar(255)`, `nvarchar(max)`, `decimal(10, 2)`, `datetime2(7)` on SQL Server; `integer`, `numeric(12,2)`, `varchar(200)`, `timestamp(0)` on PostgreSQL. |
| `rows-unordered` | Like `rows`, with the rows of a result set in any order. A row expected twice must come twice. The result sets are still compared by position. |
| `rows-with-schema-unordered` | `rows-unordered`, and the SQL types are equal too. |
| `has-rows` | The first actual result set has at least one row. |
| `row-count=N` | There is exactly one actual result set and it has exactly N rows. |
| `empty` | Same as `row-count=0`. |
| `single-row` | Same as `row-count=1`. |
| `no-error` | The script ran without an error. Result sets before the assert are ignored. For a test with a check of its own, and for one that only runs its script (`select * from dbo.Orders;`). |

- Only `rows` and its variants take expected result sets. After another assert a result set fails the test.
- Assert values are case-insensitive, and spaces around them and around `=` are ignored (`Row-Count = 3` works). An unknown value fails the test with the list of the supported ones. `N` is digits only: `row-count=-1` and `row-count=+3` fail too.

**The order of rows.** `rows` and `rows-with-schema` check it. Use them when the tested code promises an order (its last `select` has `order by`). When it does not, the order can change with an index or a plan (verified on SQL Server 2025: a new index reversed the rows of a procedure): use `rows-unordered`, or add `order by` to the act (`select * from get_orders() order by order_id` on PostgreSQL). Do not sort the output of a SQL Server procedure through `insert into #t exec ...`: the names and types of its columns are lost, and it fails when the procedure itself uses `insert ... exec` (Msg 8164), returns result sets with other columns (Msg 213) or runs `rollback` (Msg 3915) (verified).

**A test of an error: the `expect` result set.** A test that a procedure rejects bad input, or that a constraint holds, states the error **before the act** and has no assert, because nothing after the error runs:

```sql
-- Arrange
insert into dbo.Customers (CustomerId) values (1);

-- Expect
select 'error' as expect, 'Id must be positive.' as message;

-- Act: the last statement of the test
exec dbo.AddOrder @CustomerId = 1, @Id = -1;
```

- The first column is named `expect` (case-insensitive), its only value is `error`. Then `message`, `code` or both, in one row. Every one given must match; `NULL` and white space count as not given. Another column (`mesage`), several rows or none, and a second `expect` fail the test.
- `message`: a part of the text of the error, case-sensitive. It is not a `LIKE` pattern: `%`, `_` and `[ ]` are ordinary characters. To skip a middle that changes from run to run, give `message` more than once: `select 'error' as expect, 'Customer 5 already has order' as message, 'in progress' as message;` matches `Customer 5 already has order 1234 in progress.` The text must contain every part, in any order. Non-ASCII text on SQL Server: `N'...'`. On PostgreSQL the text is the message alone, without the SQLSTATE, `DETAIL` and `HINT`.
- A violated constraint or unique index: give its name, `select 'error' as expect, 'CK_Users_Name' as message;`. Not the whole text: on SQL Server the text of 547 has the name of the database, which is random in a test.
- `code`: the error number on SQL Server (`50001`, a number or a text), the SQLSTATE on PostgreSQL (`'23514'`). Alone it is too coarse for a constraint: a `CHECK` and a `FOREIGN KEY` violation are both 547 on SQL Server.
- You do not know the text: write `select 'error' as expect;` alone and run the test. It fails, because it would pass on any error, and gives the error with the line to paste. Check that it is the error you mean, and paste the line as it is: it has only the part of the text that is the same in every database. No line: the error comes from the call itself (a wrong name, a wrong or missing parameter, a value of a wrong type).
- It does not matter what the code does with the transaction after the error: a handler with `rollback`, `XACT_ABORT ON`, a failed conversion, a procedure that leaves its transaction open (verified on SQL Server 2025). Only a `COMMIT` of the test's transaction before the error fails the test, on PostgreSQL also a `ROLLBACK` in the test (8.2). On SQL Server the test also fails when the code catches an error with `XACT_ABORT ON` or a failed conversion and goes on in the transaction, for example writes a log (8.2). What it writes after its `rollback`, such as a row of a log, stays in the test database (8.2). Do not catch the error in the test.
- An error before the `expect` result set fails the test, on SQL Server also one after which the batch goes on (a constraint violation). Result sets that the act returns before its error are ignored.
- Only an error of a statement counts. A timeout, a broken connection and an error that ends the session (SQL Server severity 20 and higher, PostgreSQL `FATAL`) fail the test.
- `expect` and `assert` in one test fail it, but only when the act raises no error: an assert after an error never runs.
- A column of the act that is first in its result set and is named `expect` needs another alias.
- One error per test, and nothing after it is checked. SQL Server: when the act raises several (`raiserror`, then `throw`), only the first one is compared (verified).
- PostgreSQL: a deferred constraint is checked at the commit, which a test never reaches. End the act with `set constraints all immediate;` (verified).

**How values are compared.** `rows` and its variants write each value as JSON (`System.Text.Json`) and compare the texts. A failed test prints them, whatever the culture of the machine: `null, 150.00, "test-user", "2026-01-01T00:00:00"`.
- `int` 10 equals `bigint` 10. `decimal` 150.00 does **not** equal `int` 150 or `decimal` 150.0; the scale must match. Cast expected values: `cast(150 as decimal(10,2))`.
- Strings are compared exactly (case- and whitespace-sensitive). `NULL` equals only `NULL`.
- Dates: cast the expected value to the type of the column, `cast('2026-01-01' as date)`. A `date` is `"2026-01-01T00:00:00"` on SQL Server, so the string `'2026-01-01'` never equals it, and `"2026-01-01"` on PostgreSQL, so it equals that string and never a `timestamp` at midnight (verified). A `time` is `"10:00:00"` on both. A `timestamptz` is read as UTC (`...Z`) and equals only a `timestamptz`: `cast('2026-01-01 00:00:00+00' as timestamptz)`.
- Column names: SQL Server gives unnamed expressions an empty name, so `select dbo.F(1)` against `select cast('x' as nvarchar(10))` compares fine. PostgreSQL names them (`?column?`, or the function name), so alias both sides.
- An array is the JSON array of its elements: `array_agg` of a nullable column is `[10,null,30]` and equals `array[10, null, 30]`, not `array[10, 30]` or `array[null, 10, 30]`.

**SQL types in `rows-with-schema`:**
- PostgreSQL drops the length and precision of the columns a function returns: `returns table (name varchar(50), at timestamp(0), total numeric(10,2))` gives `text`, `timestamp` and `numeric` (verified). Cast the expected values without them: `cast('2026-01-01' as timestamp)`.
- PostgreSQL `timestamp(6)` equals `timestamp` (also `timestamptz`, `time`, `timetz`, `interval`), as `datetime2` is `datetime2(7)` on SQL Server.
- A PostgreSQL domain and a SQL Server alias type are compared as their base type. The length or precision of a PostgreSQL domain counts: a column of `create domain ts0 as timestamp(0)` is `timestamp(0)`, also through a domain over `ts0`, and the expected value may be `cast(... as ts0)` or `cast(... as timestamp(0))`. A domain over an enum is the enum (`public.mood`), an array of `ts0` is `timestamp without time zone[]` (verified).
- SQL Server `json`, `vector` (without its dimension), `geography` and `hierarchyid` are compared by their name alone. The fields of a PostgreSQL `interval` (`interval year`) are not compared.
- A column whose type the test changed (`alter table ... alter column ... type`) has the new type.

**Values that cannot be read.** DbLive reads every value of every result set, so such a value fails the test with any assert, also with `no-error`: `Cannot read the value of the column 'p' in row 1 of result set 1, of the type public.pair: <the error of Npgsql or SqlClient>`. The result sets are counted from 1 in the order the script returns them, the assert result set included. Select the value as text:

| PostgreSQL (verified with Npgsql 10.0.1; 11.0.0 differs only in the `reg*` types) | Select instead |
|---|---|
| A composite type: a column, `select f()` of a function that returns one, an array of it, one inside `row(...)`; the row of a table, `select u from users u` (of the type `-.-`) | `p::text` (`"(1,x)"`), or its fields: `(p).*`, `select * from f()`. Also `row((p).*)`: `rows` compares it as the array of its fields (`[1,"x"]`), and `rows-with-schema` names it `record`, without the types of its fields |
| A value of a type that the test or its `setup.test.sql` creates: an enum, a range type, a composite type, an array of one, a domain over one (of the type `-.-`). A domain over a built-in type is read | Text, or create the type in a migration (Section 11.1) |
| `regclass`, `regproc`, `regprocedure`, `regoper`, `regoperator`, `regnamespace`, `regrole`, `regdictionary`, `regcollation` (Npgsql 11 reads these, see below), `pg_snapshot`, `txid_snapshot` and their arrays | `'pg_class'::regclass::text` |
| A `numeric` `NaN`, infinity or one beyond `decimal` (`1e40`) | `float8` or text |
| An `interval` with months or years | Text, or `extract(epoch from ...)` |
| A `date` before the year 1 or after 9999, a `timestamp` after 9999 | Text |
| An array of `tid` or `pg_lsn` (a single value is read); a multidimensional array with a NULL element (`array[[1, null], [3, 4]]`); an array with a NULL element of a range type created in the database (`create type floatrange as range (subtype = float8)`) | Text |
| `aclitem`: fails in the server, `42883: no binary output function available for type aclitem` | Text |

| SQL Server (verified with Microsoft.Data.SqlClient 6.1.8) | Select instead |
|---|---|
| `geography`, `geometry` and `hierarchyid` without the `Microsoft.SqlServer.Types` package in the test project, a CLR type of the user without its assembly: `Could not load file or assembly ...` | `.ToString()` (`"POINT (2 1)"`, `"/"`), or add the package to the test project |
| A `decimal`, also in a `sql_variant`, with more than 28 or 29 significant digits (the largest is `79228162514264337593543950335`) or more than 28 digits after the point: `Conversion overflows.` Trailing zeros of the fraction do not count | `cast(v as varchar(40))` |

A value that is read, but that `rows` can write neither as JSON nor as text, such as a multidimensional array, fails with `Cannot compare the actual value of the column 'v' in row 1, of the type <type>: <reason>`: select it as text too. An array of `timestamp`, `timestamptz`, `tsrange` or `tstzrange` that fails with `A CLR type 'System.Object' was passed ...`: remove `Array Nullability Mode` from the connection string (Section 17.2).

**Values that compare in an unexpected way:**
- Compared by their .NET text, so they equal a string with that text too: PostgreSQL `macaddr` and `macaddr8` (`"08002B010203"`), `inet` with its netmask (`"192.168.0.1/24"`; `"192.168.0.1"` for `/32` and `/128`), `pg_lsn` (`"16/B374D848"`), `tsquery` (`"'a' & 'b'"`), `tsvector` with its positions and weights (`"'a':1A,2 'b':3"`), `path`, open or closed (`"[(0,0),(1,1)]"`, `"((0,0),(1,1))"`), the last three also in a one-dimensional array; SQL Server `geography`, `geometry` (without the SRID) and `hierarchyid`, read with `Microsoft.SqlServer.Types`. The text of a `tsquery` and a `path` can differ from `::text` in PostgreSQL: `"'a' <-> 'b' & 'c'"` for `'a' <-> ( 'b' & 'c' )`, `1E+20` for `1e+20`.
- `NaN`, `Infinity` and `-Infinity` of `real` and `double precision` equal themselves, also inside arrays. They are written as strings, so in `rows` a `NaN` equals the text `'NaN'` too; `rows-with-schema` tells them apart.
- `'infinity'::date` is read as the largest value of .NET and equals `'9999-12-31'::date`.
- An `interval` of days and less is compared by its length: `interval '1 day 02:00'` equals `interval '26 hours'`.
- `regtype` and `regconfig`, with Npgsql 11 all the `reg*` types and their arrays, are read as their OID, a number: `pg_typeof(x)` equals `'integer'::regtype` and not the text `'integer'`, and a failed test prints `23`. Select them as text to compare names.
- A SQL Server `decimal` with a scale above 28 is read with 28: `cast(0.5 as decimal(38, 38))` equals `cast(0.5 as decimal(38, 28))`.

**The message of a failed test** has what one run can tell: read it whole before you change anything. It states what differs, not which side is wrong: do not copy the actual rows into the expected ones without checking that the code is right. Checked in this order: the number of result sets, then for each its columns, the number of rows, the values. Every list shows its first 10 rows (or result sets), then `... and N more`.

```
Data for one or more rows does not match: 2 of 3 rows.
[Row 2] Status: expected "Paid", actual "Cancelled"
[Row 3] Amount: expected 150 (int), actual 150.00 (decimal(10, 2)); Note: expected null, actual "x"
```

The SQL types stand there only when they explain the difference. A column without a name, or with a name that occurs twice, has its number (`column 2`, `Id (column 4)`).

A missing or extra row shifts the rows after it. Then the message lists the rows without an equal row on the other side. Here 4 rows are not at their place, and 1 is not there at all:

```
Data for one or more rows does not match: 4 of 4 rows by position, 1 in any order.
Columns: Code: varchar(10)
Expected rows not found: 1
[Row 1]> "A"
Actual rows not expected: 1
[Row 4]> "E"
```

- The same lists come with another number of rows (`Expected 2 row(s), but 3 received.`; a list without rows is left out) and with `rows-unordered` (`... does not match, in any order:`).
- `The rows are the same, in another order. ...` (`rows`, `rows-with-schema`): the code promises the order, then it is a bug in the code, keep `rows`. It does not: `rows-unordered`. `The other rows are the same, in another order. ...`: some rows are missing or extra, and the rest is in another order too. Without that line the order of the rest is right, except that rows that one side has more often than the other are not checked.
- Other columns: the expected and the actual columns and the actual rows, no comparison of values.
- `row-count=N`, `empty` and `single-row`: the actual rows. Another number of result sets: each one that came, with its columns. Several expected result sets: every one that fails, under its line `Result set N:`.
- A value whose printed text has more than 200 characters: by column, the place of the first difference (`Body: differs from character 1532`) and 40 characters on each side of it. The place and the length are those of the text itself, as `substring` counts them, and of the printed text for an array or `varbinary`. Under `Actual rows:` and against `NULL`, the first 200 characters and the length. Under `Expected rows not found` and `Actual rows not expected`, whole.
- `Cannot compare the ...` stands in place of the lists. Under `Actual rows:` such a value is `<cannot be printed: <type>>`.

### 8.4 Examples

**One problem, one test.** A recommendation, not a rule: simple tests that check one thing are easier to write and to understand. Two cases are better as two files, each with a name that says what it checks: an insert and an update, the old and the new application, a change that counts and one that does not. Two acts with one expected result can hide a mistake: one `update` has to add 1 to `RevisionNumber`, the next one must not, and the expected 1 is right too when the wrong one added it (verified). One act that writes several tables is one problem: compare them in one test (below). Rows that the cases share go into `setup.test.sql`. Take the id of a new row from the insert, not from a literal, on SQL Server `output inserted.UserId into @NewUsers` (without `into` Msg 334 on a table with a trigger).

SQL Server, exact values:

```sql
-- Arrange
set identity_insert dbo.Users on;
insert into dbo.Users (UserId, Name) values (10, 'TestUser10');

-- Act / Assert

-- Actual
exec dbo.GetUser_v2 @UserId = 10;

select assert = 'rows';

-- Expected
select 10 as UserId, 'TestUser10' as Name;
```

SQL Server, a procedure that promises no order of its rows:

```sql
exec dbo.GetOrdersByStatus @Status = 'Pending';

select assert = 'rows-unordered';
select OrderId, CustomerId from (values (3, 103), (1, 101)) as t (OrderId, CustomerId);
```

SQL Server, row count and types:

```sql
exec dbo.GetUser_v2 @UserId = -999;
select assert = 'row-count=0';
```

```sql
select dbo.GetFullName('first', 'last');
select assert = 'rows-with-schema';
select cast('first last' as nvarchar(255));
```

SQL Server, custom check:

```sql
declare @cnt int = (select count(*) from dbo.Users where Name = 'Admin');
if @cnt != 1 throw 50000, 'Expected one admin user.', 0;

select assert = 'no-error';
```

A violated constraint (SQL Server and PostgreSQL alike; Section 8.3, `expect`):

```sql
insert into users (email, name) values ('a@example.com', 'A');

select 'error' as expect, 'uq_users_email' as message;

insert into users (email, name) values ('a@example.com', 'B');
```

SQL Server, several result sets in one test: what the procedure returns and what it wrote to the tables. `rows` and its variants compare as many result sets as you expect, by position:

```sql
exec dbo.CreateOrder @CustomerId = 7;
select CustomerId, Status from dbo.Orders;
select Event from dbo.OrderLog;

select assert = 'rows';

select 7 as CustomerId, 'New' as Status;   -- what the procedure returned
select 7 as CustomerId, 'New' as Status;   -- dbo.Orders
select 'Created' as Event;                 -- dbo.OrderLog
```

To expect no rows in one of them, select its columns with a condition that is never true: `select 0 as CustomerId where 1 = 0;` (both engines). The assertion is the same for all result sets of a test: `rows-unordered` for one and `rows` for another take two tests, with the arrange in a shared `setup.test.sql`.

Folder setup shared by several tests (`Tests/Orders/setup.test.sql` inserts three orders):

```sql
-- Tests/Orders/select-orders.test.sql
select OrderId from dbo.Orders;
select assert = 'row-count=3';
```

(`select count(*) ...` returns one row, so pairing it with `row-count=3` would fail. Count rows, not counts.)

PostgreSQL:

```sql
select * from get_album_summary(1);

select 'rows-with-schema' as assert;

select 1 as album_id
     , 'For Those About To Rock We Salute You' as album_title
     , 'AC/DC' as artist_name
     , cast(10 as bigint) as tracks_count
     , cast(10 as bigint) as sold_quantity
     , cast(9.90 as numeric) as total_amount
```

```sql
select * from genre;
select 'has-rows' as assert;
```

### 8.5 Replacing dependencies (fakes, mocks, spies)

To test an object without the tables and procedures it depends on, replace them in `setup.test.sql`: DDL runs in the transaction of the test, and the rollback restores the original objects. Put the tests that need the replacements in a folder of their own: the setup applies to every test of its folder. The examples and the error messages below are verified on SQL Server 2022 and PostgreSQL 18.

`PlaceOrder` inserts into `Orders` (foreign key to `Customers`) and calls `SendEmail`. SQL Server:

```sql
-- Tests/PlaceOrder/setup.test.sql
alter table dbo.Orders nocheck constraint all;

create table dbo.EmailLog (Recipient nvarchar(200));
go

create or alter procedure dbo.SendEmail
    @To nvarchar(200)
as
    insert into dbo.EmailLog (Recipient) values (@To);
```

```sql
-- Tests/PlaceOrder/sends-email.test.sql
exec dbo.PlaceOrder @CustomerId = 1;

select Recipient from dbo.EmailLog;
select 'rows' as assert;
select 'customer1@example.com' as Recipient;
```

PostgreSQL:

```sql
-- Tests/PlaceOrder/setup.test.sql
set local session_replication_role = replica;

create table email_log (recipient text);

create or replace procedure send_email(recipient text)
language sql
as $$
    insert into email_log (recipient) values (recipient);
$$;
```

```sql
-- Tests/PlaceOrder/sends-email.test.sql
call place_order(1);

select recipient from email_log;
select 'rows' as assert;
select 'customer1@example.com' as recipient;
```

SQL Server:
- `nocheck constraint all` switches off the foreign keys and check constraints of that table only. `NOT NULL`, primary keys and unique constraints stay: give those columns a value.
- Without a setup file, in the test itself: `exec('create or alter procedure ...')`, because a test file is one batch. A function is replaced the same way with `create or alter function`.
- A function used by a `WITH SCHEMABINDING` object cannot be replaced: `Cannot ALTER 'dbo.Tax' because it is being referenced by object 'vTax'.`
- No other test sees the replaced objects, and no lock is needed: a test that replaces objects runs alone, also with `NumberOfThreadsForTestsRun` above 1 (Section 8.2). An isolation level would not do it: while the transaction is open, SQL Server runs the replacement in the other sessions too, also in a `Serializable` transaction, when their batch begins with the `exec` (verified on SQL Server 2022 and 2025).

PostgreSQL:
- `session_replication_role = replica` switches off the foreign keys and the ordinary triggers of all tables until the end of the transaction. Check constraints and `NOT NULL` stay. It needs a superuser (the user of the test container is one). Without one: `alter table orders drop constraint orders_customer_id_fkey;` in the setup, which locks both tables until the rollback.
- Repeat the argument types exactly: with other types `create or replace` creates an overload, and the code under test may still call the original. Another parameter name fails with `42P13: cannot change name of input parameter "recipient"`, another return type with `42P13: cannot change return type of existing function`.
