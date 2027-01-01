# Unit Testing

DbLive tests are plain `.sql` files with Arrange, Act and Assert sections. Every test runs inside a transaction that is **always rolled back**, so tests need no cleanup and can run again and again.

The tests run as normal xUnit tests in Visual Studio Test Explorer and in `dotnet test`, one test case per file (package `DbLive.xunit.v3`, for xUnit v3). You need no shared test database: the test fixture deploys your scripts into a new database, in Docker (Testcontainers) or on a local server, runs the tests against it and drops it at the end. SQL tests then work like ordinary C# unit tests: every developer and every CI run gets the same database, built from the same scripts.

A deployment never runs the tests, so a production deployer does not. For MSTest there is a [recipe](#mstest); for other test frameworks see [SQL tests in another test framework](#sql-tests-in-another-test-framework).

Tutorial: [Add a Stored Procedure and a Unit Test](stored-proc-and-unit-test.md).

## Where tests live

| Location | Which files are tests |
|----------|-----------------------|
| `Tests` and its subfolders | every `.sql` file except `setup.test.sql` |
| `Code` and its subfolders | every `*.test.sql` file except `setup.test.sql` |
| `Migrations` and its subfolders | `<version>.<name>.test.sql`: a [test of the migration](migration-tests.md) of that version, on the rows of `<version>.setup.test.sql` |

Keep a test next to the object it tests (`Code/dbo/GetUser.sql` and `Code/dbo/GetUser.test.sql`). Several tests of one object are named `<object>.<case>.test.sql`: `GetUser.not-found.test.sql`. Use `Tests` for checks that span several objects or verify data rules.

Write a test for every code object, at least one that calls it. A successful deployment does not show that the code works: SQL Server creates a procedure that reads a table that does not exist, and PostgreSQL creates a `plpgsql` function that reads a missing table or column. Both fail only when they are called, in a test or in production. The simplest test, which only runs the object, finds that:

```sql
exec dbo.GetUser @UserId = 1;
select 'no-error' as assert;
```

On SQL Server, add one test that checks all objects at once: [All code still compiles](#all-code-still-compiles-sql-server).

Write a [migration test](migration-tests.md) for every migration that moves or changes existing rows. In the test database it runs on empty tables, so a mistake in it shows nowhere else. The rest of this page is about the tests in `Tests` and `Code`.

### A test under a wrong name

`Code/get_user_test.sql` and `Code/GetUserTests.sql` have the names of code objects, so DbLive runs them as code. Only a test returns a result set whose first column is `assert` or `expect`, so a deployed script that returns one stops the deployment:

```text
Deploy code file error. File path: Code/get_user_test.sql. The file is a SQL test, so it is not retried.
The script is a SQL test: it returns a result set whose first column is 'assert'. DbLive does not deploy tests. Name the file '<name>.test.sql', or move it to the Tests folder, where a test can have any name. ...
```

This holds for every deployed script: code files, migrations, breaking scripts, `BeforeDeploy` and `AfterDeploy`. The tests deploy the project to a test database first, so the first `dotnet test` finds the file. Code files and migrations run in a transaction, and nothing of the test stays. A script without one (`BeforeDeploy`, `AfterDeploy`, a breaking script of the `Code` folder, a migration with `TransactionWrapLevel: None`) leaves what it committed.

Test data under a wrong name has no assert and is not found: its name is always `setup.test.sql`.

## Anatomy of a test

```sql
-- Arrange
set identity_insert dbo.Users on;
insert into dbo.Users (UserId, Name) values (10, 'TestUser10');
set identity_insert dbo.Users off;

-- Act / Assert

-- Actual
exec dbo.GetUser @UserId = 10;

select assert = 'rows';

-- Expected
select 10 as UserId, 'TestUser10' as Name;
```

What belongs to which section:

- **Arrange**: the rows that the test needs. When a [`setup.test.sql`](#shared-setup-with-setuptestsql) or a migration inserts them, name the file in a comment.
- **Act**: only what is tested.
- **Assert**: the `select` that reads back what the act changed, the assert result set and the expected rows.
- **Act / Assert**: one section, when the act itself returns the rows to check, like the procedure above.

A test of an error has Arrange, [Expect](#expected-errors) and Act. The sections are comments for the reader, DbLive does not read them: leave out a section that would be empty.

The **assert result set** is a result set whose first column is named `assert` (in any case). Its value chooses the assertion. Result sets returned **before** it are the actual results; result sets **after** it are the expected results. Statements that return no result set (`insert`, `set`, `declare`) are ignored.

Every test needs an assert result set: it says what the test checks. A test of an error has an [`expect` result set](#expected-errors) instead. A test with neither fails, also an empty file, so a mistake does not silently turn the assertion off. When the column is misspelled (`select asstert = 'rows'`), has no alias (`select 'rows'`) or is not the first one (`select count(*) as n, 'row-count=3' as assert`), the message names it:

```text
The test has no assert result set. Add one, for example: select 'rows' as assert; a test that checks with throw: select 'no-error' as assert; a test of an error, before the act: select 'error' as expect, 'a part of its text' as message. A result set with the value 'rows' looks like an assert result set, but its first column is named 'asstert'. If it is the assert, name the column 'assert': select 'rows' as assert.
```

!!! warning "No `GO` in SQL Server test files"
    A test file is executed as a single batch, so `GO` is a syntax error there. `setup.test.sql`, migrations and code files may use `GO`.

### One problem, one test

This is a recommendation, not a rule: simple tests that check one thing are easier to write and to understand, and when one fails you know what broke. Two cases are better as two files next to each other, each with a name that says what it checks. In DemoMSSQL [`007.new-app-updates-are-synced.test.sql`](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Migrations/007.new-app-updates-are-synced.test.sql) changes existing rows, and [`007.new-app-inserts-are-synced.test.sql`](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Migrations/007.new-app-inserts-are-synced.test.sql) adds new ones.

- **Two acts with one expected result can hide a mistake.** One `update` has to add 1 to `RevisionNumber`, the next one must not. The expected 1 is right too when the wrong one added it. In AdventureWorks these are two tests: [`change_adds_a_revision`](https://github.com/zacoders/DbLive/blob/main/src/Demo/AdventureWorks/AdventureWorks.Database/Scripts/Code/Triggers/Purchasing.uPurchaseOrderHeader.change_adds_a_revision.test.sql) and [`status_adds_no_revision`](https://github.com/zacoders/DbLive/blob/main/src/Demo/AdventureWorks/AdventureWorks.Database/Scripts/Code/Triggers/Purchasing.uPurchaseOrderHeader.status_adds_no_revision.test.sql).
- **One act that writes several tables is one problem.** Compare them in one test: [Several result sets in one test](#several-result-sets-in-one-test).
- **Rows that the cases share** go into [`setup.test.sql`](#shared-setup-with-setuptestsql).
- **Take the id of a new row from the insert**, not from a literal: on SQL Server `output inserted.PersonId into @NewPersons`. The reader sees where the id comes from. Without `into` the insert fails on a table with a trigger (Msg 334).

## Assertions

| Assert | Passes when |
|--------|-------------|
| `rows` | There are as many actual result sets as expected ones, and each expected result set matches the actual result set at the same position: same column names (case-sensitive, character by character) in the same order, same number of rows, same values row by row. |
| `rows-with-schema` | Like `rows`, and the SQL column types match as well (for example `nvarchar(255)` vs `nvarchar(100)` fails, and `time(3)` vs `time(7)`; on PostgreSQL `timestamp(0)` vs `timestamp`). PostgreSQL returns the columns of a function without their length and precision (`varchar(50)` as `text`, `timestamp(0)` as `timestamp`), so cast the expected values of a function without them. A PostgreSQL domain is compared as its base type with the length or precision of the domain (a column of `create domain ts0 as timestamp(0)` is `timestamp(0)`), a SQL Server alias type as its base type. |
| `rows-unordered` | Like `rows`, but the rows of a result set may come in any order. A row expected twice must come twice. |
| `rows-with-schema-unordered` | Like `rows-unordered`, and the SQL column types match as well. |
| `has-rows` | The first actual result set has at least one row. |
| `row-count=N` | There is exactly one actual result set, with exactly N rows. N is digits only: `row-count=-1` and `row-count=+3` are errors. |
| `empty` | Shortcut for `row-count=0`. |
| `single-row` | Shortcut for `row-count=1`. |
| `no-error` | The script ran without an error. Result sets before the assert are ignored. Use it for [custom checks](#custom-checks), and for a test that only checks that a script runs. |

Only one assert result set is allowed per test. Assert values are case-insensitive.

To test that the code raises an error, see [Expected errors](#expected-errors).

Only `rows` and its variants compare the result sets after the assert. After any other assert a result set fails the test, because nothing would compare it: `The assert 'has-rows' compares no rows, but a result set comes after it.` If the assert stands before the act, the message says to move it.

### Expected errors

A test that a procedure rejects bad input, or that a constraint holds, states the error it expects **before** the act:

=== "SQL Server"

    ```sql
    -- Arrange
    insert into dbo.Customers (CustomerId) values (1);

    -- Expect
    select 'error' as expect, 'Id must be positive.' as message;

    -- Act
    exec dbo.AddOrder @CustomerId = 1, @Id = -1;
    ```

=== "PostgreSQL"

    ```sql
    -- Arrange
    insert into customers (customer_id) values (1);

    -- Expect
    select 'error' as expect, 'id must be positive' as message;

    -- Act
    call add_order(1, -1);
    ```

The test passes when the act raises this error, and fails when it raises another one or none. Such a test has no assert: nothing after the error runs. The act is the last statement of the test.

Give `message`, `code` or both:

| Column | Matches when |
|--------|--------------|
| `message` | The text of the error contains it, case-sensitive, character by character. For a violated constraint or unique index give its name: `'CK_Users_Name' as message`. On SQL Server write a text with non-ASCII characters as `N'...'`. |
| `code` | It is the error number on SQL Server (`50001`), the SQLSTATE on PostgreSQL (`'23514'`). Too coarse for a constraint: on SQL Server a `CHECK` and a `FOREIGN KEY` violation have the same number, 547. |

`message` is not a `LIKE` pattern: `%` in it is an ordinary character. When the middle of the text changes from run to run, such as a generated ID, give `message` twice, with the part before it and the part after it. The text must contain both:

```sql
-- Customer 5 already has order 1234 in progress.
select 'error' as expect, 'Customer 5 already has order' as message, 'in progress' as message;
```

You need not know the text beforehand. Write `select 'error' as expect;` and run the test. It fails, because it would pass on any error, and gives the line to paste:

```text
The 'expect' result set gives neither 'message' nor 'code', so any error would pass the test.
The test raised this error:
Message: The INSERT statement conflicted with the CHECK constraint "CK_Users_Name". The conflict occurred in database "DbLive--1f0c", table "dbo.Users", column 'Name'.
Code:    547
The line below has only a part of the text: the whole text can name the test database, which has another name on the next run.
To expect it, write:
select 'error' as expect, 'CK_Users_Name' as message;
```

Check that it is the error you mean. The line has only the part of the text that is the same in every database: the whole text above names the test database, which has another name on the next run. When the error comes from the call itself, such as a misspelled procedure or a missing parameter, there is no line to paste, and the message says to check the call.

- An error before the `expect` result set, in the Arrange part, fails the test.
- Do not catch the error in the test. The code may do with its transaction what it does in production: a handler with `rollback`, `XACT_ABORT ON` and a failed conversion all work. Only a [`COMMIT` of the test's transaction](#code-that-rolls-back-the-transaction) before the error fails the test, on PostgreSQL also a `ROLLBACK` in the test itself. On SQL Server the test also fails when the code [catches an error that dooms the transaction](#code-that-rolls-back-the-transaction) and goes on in it.
- Only an error of a statement counts. A timeout or a broken connection fails the test.
- Result sets that the act returns before its error are ignored.
- When the act raises several errors on SQL Server (`raiserror`, then `throw`), only the first one is compared. A [Msg 266 that only a test gets](#msg-266-in-a-test) does not count.
- PostgreSQL checks a deferred constraint at the commit, which a test never reaches. End the act with `set constraints all immediate;`.
- A column of the act that is first in its result set and is named `expect` needs another alias.

### Custom checks

Raise an error to fail the test, and end it with the assert `no-error`:

```sql
-- SQL Server
declare @cnt int = (select count(*) from dbo.Users where Name = 'Admin');
if @cnt != 1 throw 50000, 'Expected one admin user.', 0;

select assert = 'no-error';
```

```sql
-- PostgreSQL
do $$
begin
    if (select count(*) from users where name = 'Admin') != 1 then
        raise exception 'Expected one admin user.';
    end if;
end $$;

select 'no-error' as assert;
```

`no-error` checks nothing by itself. For an error that the act should raise, use [`expect`](#expected-errors).

### All code still compiles (SQL Server)

A breaking script can drop a column that a procedure still reads. SQL Server does not complain, and the next call of the procedure fails. One test can check every procedure, function, view and trigger of the database. It compiles each of them again with `sp_refreshsqlmodule` and runs none, so it needs no parameters, and it also checks the branches that no other test reaches. Copy [`code-compiles.test.sql`](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Tests/code-compiles.test.sql) from DemoMSSQL into your `Tests` folder:

```sql
--8<-- "src/Demo/DemoMSSQL/Scripts/Tests/code-compiles.test.sql"
```

The [deployment test](deployment-tests.md) runs it after the release and again after the breaking phase, where a dropped column shows. A failed test lists every broken object:

```text
[ERR] FAILED: Tests/code-compiles.test.sql. Error Message:
VIEW [dbo].[UsersWithPhone]: Invalid column name 'Phone'.
SQL_STORED_PROCEDURE [dbo].[GetUser]: Invalid column name 'Phone'.
```

- It does not replace the tests that call the objects. The comment at the top of the script says what it does not find, for example a missing table that a procedure reads.
- It leaves out the functions that a table uses in a check, a default or a computed column: SQL Server does not let `sp_refreshsqlmodule` alter them. Write a test that calls such a function.
- An existing database can have objects that are broken and that nobody uses. Drop them, or leave them out in the `where` of the cursor: `and concat(s.name, '.', o.name) not in ('dbo.Legacy')`.
- PostgreSQL needs the extension `plpgsql_check` for such a check, and the image `postgres:18` does not have it. There, only a test that calls the function finds the missing column.

### Rows in any order

A query without `order by` may return its rows in any order, and a new index or another plan can change it. `rows` compares the rows by position, so a test of such a procedure can fail although the procedure is right. Use `rows-unordered`:

```sql
-- Act / Assert: the procedure has no "order by"

-- Actual
exec dbo.GetOrdersByStatus @Status = 'Pending';

select assert = 'rows-unordered';

-- Expected
select OrderId, CustomerId from (values (3, 103), (1, 101)) as t (OrderId, CustomerId);
```

When the procedure promises an order, keep `rows`: it checks the order too. If `rows` fails only because of the order, its message says so: `The rows are the same, in another order.`

A failed `rows-unordered` lists the expected rows that were not found and the actual rows that were not expected, the first 10 of each (see [What a failed test shows](#what-a-failed-test-shows)). Several result sets are still compared by position.

### Several result sets in one test

`rows` and its variants compare as many result sets as you expect, by position. So one test can check what a procedure wrote to several tables:

=== "SQL Server"

    ```sql
    -- Act
    exec dbo.CreateOrder @CustomerId = 7;

    -- Assert

    -- Actual result 1
    select CustomerId, Status from dbo.Orders;
    -- Actual result 2
    select Event from dbo.OrderLog;

    select assert = 'rows';

    -- Expected result 1
    select 7 as CustomerId, 'New' as Status;   -- dbo.Orders
    -- Expected result 2
    select 'Created' as Event;                 -- dbo.OrderLog
    ```

=== "PostgreSQL"

    ```sql
    -- Act
    call create_order(7);

    -- Assert

    -- Actual result 1
    select customer_id, status from orders;
    -- Actual result 2
    select event from order_log;

    select 'rows' as assert;

    -- Expected result 1
    select 7 as customer_id, 'New' as status;   -- orders
    -- Expected result 2
    select 'Created' as event;                  -- order_log
    ```

- To expect no rows in one of the result sets, select its columns with a condition that is never true: `select 0 as CustomerId where 1 = 0;`.
- The message of a failed test names the result set: `Result set 2:`.
- The assertion is the same for all result sets of a test. To compare one with `rows-unordered` and another with `rows`, write two tests and put the arrange into a shared [`setup.test.sql`](#shared-setup-with-setuptestsql).

### What a failed test shows

The message of a failed test has everything that one run can tell, so that you, or an AI agent, can fix the cause without running the test again to see more. `rows` names each row and each column that differs, with the SQL types when they are the difference:

```text
Data for one or more rows does not match: 2 of 3 rows.
[Row 2] Status: expected "Paid", actual "Cancelled"
[Row 3] Amount: expected 150 (int), actual 150.00 (decimal(10, 2)); Note: expected null, actual "x"
```

When the number of rows is wrong, `rows` and its variants list the rows that have no equal row on the other side:

```text
Expected 2 row(s), but 3 received.
Columns: CustomerId: int,Status: nvarchar(20)
Expected rows not found: 1
[Row 2]> 2, "Paid"
Actual rows not expected: 2
[Row 2]> 2, "Cancelled"
[Row 3]> 3, "New"
```

`rows` shows the same lists when a missing row has shifted the rows after it: `4 of 4 rows by position, 1 in any order`. When the rows outside the lists are in a wrong order too, the message ends with `The other rows are the same, in another order.`

`empty`, `single-row` and `row-count=N` show the rows that came:

```text
Expected 0 row(s), but 2 received.
Columns: CustomerId: int,Status: nvarchar(20)
Actual rows:
[Row 1]> 1, "New"
[Row 2]> 2, "Paid"
```

A wrong number of result sets lists the ones that came, for example an extra one from `update ... output` in the Arrange part:

```text
Expected 1 result set(s), but 2 received.
Actual result sets:
[Result set 1] 1 row(s), columns: OrderId: int
[Result set 2] 3 row(s), columns: CustomerId: int,Status: nvarchar(20)
```

- Other columns than expected: both lists of columns and the actual rows.
- Several expected result sets: every one that fails, each under its `Result set N:`.
- Each list shows its first 10 rows, then `... and N more`.
- Of a value longer than 200 characters `rows` shows the place of the first difference, `Body: differs from character 1532`, and the text around it on both sides.

An error of the server fails the test with its message. On PostgreSQL the detail and the hint of the server follow:

```text
2BP01: cannot drop table t1 because other objects depend on it

DETAIL: view v1 depends on table t1
HINT: Use DROP ... CASCADE to drop the dependent objects too.
```

The detail needs `Include Error Detail=true` in the connection string of the test database. `PostgreSqlContainerFixtureBuilder` and `PostgreSqlFixtureBuilder` add it; in a [fixture builder](#1-a-fixture-builder) of your own add it yourself.

The message does not say which side is wrong. Before you change the expected rows, check that the code is right.

### How values are compared

`rows` and its variants compare each value by its JSON representation, and a failed test prints that text: `null`, `150.00`, `"test-user"`.

- `int` 10 and `bigint` 10 are equal.
- `decimal` values must have the same scale: `150.00` is not `150` and not `150.0`. Cast the expected value, for example `cast(150 as decimal(10,2))`.
- Strings are compared exactly, including case and trailing spaces.
- Compare a date or time value with a value of the same type, not with a string: cast the expected value, `cast('2026-01-01' as date)`. The text of a `date` differs by provider: `"2026-01-01T00:00:00"` on SQL Server, `"2026-01-01"` on PostgreSQL, where a `date` therefore never equals a `timestamp` at midnight. On PostgreSQL a `timestamptz` column equals only a `timestamptz` value.
- `NULL` equals `NULL` and nothing else.
- An array is compared element by element, with `null` for a NULL element: `array_agg` of a nullable column is `[10,null,30]` and equals `array[10, null, 30]`. On PostgreSQL this holds for arrays of numbers, dates and ranges too, which Npgsql alone cannot read with a NULL element. With `Array Nullability Mode=PerInstance` in the connection string Npgsql 10.0.1 cannot read an array of `timestamp` or `timestamptz` at all: leave that setting out of the connection string of the tests, or use Npgsql 10.0.2 or later.
- PostgreSQL `macaddr`, `macaddr8`, `inet`, `pg_lsn`, `tsquery`, `tsvector` and `path`, and SQL Server `geography`, `geometry` and `hierarchyid` (read with `Microsoft.SqlServer.Types`) are compared by their text. The text of an `inet` value has its netmask: `'192.168.0.1/24'::inet` differs from `'192.168.0.1/16'::inet`. A `tsvector` keeps its positions and weights, and an open `path` differs from the closed one.
- A value that cannot be compared fails the test with `Cannot compare the actual value of the column ...`: select it as text in the test.
- `NaN` and infinity of PostgreSQL `real` and `double precision` equal themselves.
- Some values cannot be read, and fail the test whatever it asserts: `Cannot read the value of the column 'p' in row 1 of result set 1, of the type public.pair: ...`, then `Select the value as text in the test.` On PostgreSQL such are a composite type (a column, or `select f()` of a function that returns one), the row of a table (`select u from users u`), a value of an enum, a range or another type that the test or its `setup.test.sql` creates (Npgsql knows only the types created before the test), `regclass` and the other `reg*` types but `regtype` and `regconfig` (Npgsql 11 reads them all, as a number, their OID), `pg_snapshot`, a `numeric` `NaN` or infinity, an `interval` with months or years, a date after the year 9999, an array of `tid` or `pg_lsn`, a multidimensional array with a NULL element. Select the value as text (`p::text`, `'users'::regclass::text`); a composite value also as its fields (`(p).*`, `select * from f()`), a `numeric` also as `float8`; create a type in a migration, not in the test. An `aclitem` fails with `no binary output function available for type aclitem`: select it as text too.
- On SQL Server such are `geography`, `geometry` and `hierarchyid` without the `Microsoft.SqlServer.Types` package in the test project (`Could not load file or assembly 'Microsoft.SqlServer.Types ...'`), and a `decimal` with more than 28 or 29 significant digits (`Conversion overflows.`). Select `.ToString()` of a `geography`, `geometry` or `hierarchyid` value, or add the package to the test project; select a `decimal` as text: `cast(v as varchar(40))`.
- Row order matters in `rows` and `rows-with-schema`; see [Rows in any order](#rows-in-any-order).
- Column names must match exactly. SQL Server gives an unnamed expression an empty name, so `select dbo.GetFullName('a', 'b')` can be compared with `select cast('a b' as nvarchar(255))`. PostgreSQL names such columns (`?column?` or the function name), so give both sides an alias.

!!! note "`rows` compares all actual output"
    `rows` fails on extra or missing result sets and rows, for example `Expected 1 result set(s), but 2 received.`, and lists what came. Every result set returned before the assert counts as actual, including output from the Arrange part (`update ... output`, a debugging `select`). Remove such output, or move the setup into `setup.test.sql`.

    On PostgreSQL a function called with `select` in the Arrange part returns a result set too, also a `void` function: `select add_user('x');` returns one row with `NULL`. `rows`, `row-count=N`, `empty` and `single-row` then fail on the extra result set, and `has-rows` checks that row and always passes. Call the function with `perform` in a `do` block, which returns nothing: `do $$ begin perform add_user('x'); end $$;`.

`row-count` counts rows of the actual result set: `select count(*) from dbo.Orders` returns **one** row. To check that there are three orders, select the orders themselves:

```sql
select OrderId from dbo.Orders;
select assert = 'row-count=3';
```

## Shared setup with `setup.test.sql`

A `setup.test.sql` file runs before **each** test in the same folder, inside the test's transaction. It works in `Tests` and in `Code`:

```text
Tests/
  Orders/
    setup.test.sql           inserts three orders
    select-orders.test.sql
    update-order.test.sql
Code/
  dbo/
    GetUser.sql
    GetUser.test.sql
    setup.test.sql           inserts test users
```

- It applies to tests in its own folder only, not to subfolders.
- It runs in the same transaction as the test, before it. Rows it inserts are visible to the test. Session state (temporary tables, variables, `SET` options) is not on SQL Server, where the test runs on a reset session and DbLive sets the isolation level of the test transaction before the test; on PostgreSQL the transaction is one session, and the test sees the temporary tables and settings of the setup. Use permanent tables: they work the same on both providers.
- It is never a test itself and never deployed as code.
- If it fails, the test does not run and fails with an error that names the setup file: `Setup file error (Tests/Orders/setup.test.sql): <error>`.

## Replacing dependencies

A test of one procedure often needs neither the tables that its tables reference nor the procedures it calls. Replace them in `setup.test.sql`, in plain SQL. DDL runs in the transaction of the test like everything else, so the rollback brings the original objects back.

Here `PlaceOrder` inserts into `Orders`, which references `Customers`, and calls `SendEmail`. The setup switches the foreign keys off and records the e-mail instead of sending it:

=== "SQL Server"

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

=== "PostgreSQL"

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

Keep the tests that need the replacements in a folder of their own: the setup applies to every test of its folder. The other tests never see the replaced objects: no test runs next to a test that replaces them, also [in parallel](#tests-that-change-database-objects-run-alone).

On SQL Server:

- `nocheck constraint all` switches off the foreign keys and the check constraints of that table. `NOT NULL`, primary keys and unique constraints stay.
- A test file is one batch, so a test that replaces a procedure without a setup file needs `exec('create or alter procedure ...')`.
- A function that a `WITH SCHEMABINDING` object uses cannot be replaced: `Cannot ALTER 'dbo.Tax' because it is being referenced by object 'vTax'.`

On PostgreSQL:

- `session_replication_role = replica` switches off the foreign keys and the ordinary triggers of **all** tables until the end of the test. Check constraints and `NOT NULL` stay. It needs a superuser, as the user of the test container is. Without one, drop the foreign key in the setup: `alter table orders drop constraint orders_customer_id_fkey;`. That locks both tables until the end of the test.
- Repeat the argument types exactly. `create or replace` with other types creates a second procedure next to the original, and the code under test may still call the original. Another parameter name or return type fails: `cannot change name of input parameter "recipient"`.

## Isolation and parallelism

- Each test runs in its own transaction with `TestsTransactionIsolationLevel` (default `Serializable`) and a timeout of twice `UnitTestItemTimeout` (default 1 minute). The transaction is rolled back after the assertion, whatever the result. A test or its `setup.test.sql` that runs longer than `UnitTestItemTimeout` fails with `ExecutionTimeoutException` on both providers: `Execution Timeout Expired. The script ran longer than its timeout of 00:01:00.` Each file has its own limit, so the two together may run up to twice `UnitTestItemTimeout`.
- A test must not end its transaction, and neither may the code it calls: see [Code that rolls back the transaction](#code-that-rolls-back-the-transaction).
- Tests run one at a time: with `[SqlFact]`, in the [deployment test](deployment-tests.md) and with `RunAllTestsAsync()`. The last two can run them [in parallel](#tests-in-parallel).

### Tests in parallel

A small test takes milliseconds: 300 tests that insert a row and read it took less than 2 seconds on SQL Server 2025, one at a time. If your project has many or long tests, the deployment test and `RunAllTestsAsync()` can run them in parallel. Set the number of threads in `settings.json`:

```json
{
    "NumberOfThreadsForTestsRun": 10
}
```

Measure both. Tests that write to and read the same tables deadlock when they run at the same time, and SQL Server looks for deadlocks only every 5 seconds, more often after it found one:

| Tests | One at a time | 10 threads |
|-------|---------------|------------|
| 300 that insert a row and read it by its key | 1.6 seconds | 0.2 to 0.6 seconds |
| 40 that write to one table without an index | 0.2 seconds | 4 to 12 seconds |

With more than one thread, DbLive keeps the tests from disturbing each other in two ways.

#### Tests that change database objects run alone

`Serializable` protects data, not the definitions of objects. While a test that replaced a procedure is running, SQL Server can run the replacement in other sessions too, before any commit, also when they are `Serializable`. A test next to it would get a wrong result, or a deadlock.

So the tests that change database objects run after the others, one at a time. DbLive recognizes them by their text and the text of their `setup.test.sql`: `create`, `alter`, `drop`, `truncate`, `disable trigger`, `enable trigger`, `sp_rename` or `sp_refreshsqlmodule`, also in a string such as `exec('create or alter procedure ...')`. Comments and temporary tables (`#t`, `create temp table`) do not count. A comment with `'`, `"`, `]` or `$` in it does count, such as `-- the customer's order: create it`: by its text alone it could also be a part of a string. The test then runs alone, which costs only time.

A change made by a procedure that the test calls is not in its text, so DbLive does not recognize it. Keep one thread if you have such tests.

#### A failed test runs again, alone

Tests that run at the same time can fail only because of each other, a different one each time, for example with a deadlock. So every test that failed in parallel runs once more, after all the others and one at a time, and the second result counts. The first failure stays in the log as a warning:

```text
[WRN] FAILED in parallel with other tests, will run again alone: Tests/Orders/add-order.test.sql. Error Message: Transaction (Process ID 68) was deadlocked on lock resources ...
[INF] PASSED: Tests/Orders/add-order.test.sql
[INF] Tests Run Result> Passed: 40, Failed: 0.
[WRN] Tests that failed in parallel with other tests and passed alone: 1. Their errors are in the warnings above.
```

- Read these warnings: a deadlock between two tests can also be one that your application has.
- When a test fails twice with different errors, look at both. A test that [commits its rows](#code-that-rolls-back-the-transaction), for example, can fail the second time with a duplicate key.
- If many tests run again, one thread is probably faster.

### Code that rolls back the transaction

On SQL Server `ROLLBACK` without a savepoint name ends the transaction of the test, also inside a procedure the test calls. The usual error handler does it:

```sql
begin catch
    if @@trancount > 0 rollback;
    throw;
end catch
```

A test that [expects the error](#expected-errors) with `expect` passes with such a procedure: write tests of errors that way. The rollback matters when the test catches the error, or when the procedure does not rethrow it.

`COMMIT` or `ROLLBACK` in a test or in `setup.test.sql` ends the transaction too, on PostgreSQL as well. DbLive compares the ID of the transaction before and after `setup.test.sql` and the test, and the test fails:

```text
The transaction of the test ended before the test did: the test, its setup.test.sql or the code they call ran ROLLBACK or COMMIT, ...
```

Some of the rows then stay in the database, and the other tests of the same test database see them. So run SQL tests [only in a temporary database](#running-the-tests-with-code-of-your-own): one that is not dropped keeps the rows for good. What stays:

- What a `COMMIT` committed stays.
- On SQL Server, what the test or the code it calls writes after the end of the transaction stays too, because it is committed at once, as in your application. An example is an error handler that rolls back and then writes a row to a log table, as in older code: the row stays, also when the test expects the error and passes. In a test that reads the log table, filter the rows of that test.

DbLive rolls back everything else.

A `COMMIT` before an error, in the test or in `setup.test.sql`, fails the test too, also when the test expects the error. On SQL Server it can be in a procedure that commits the transaction of its caller, for example with `if @@trancount > 0 commit`. On PostgreSQL a `ROLLBACK` in the test or in `setup.test.sql` before the error does the same. The error follows the message:

```text
The transaction of the test ended before the test did: the test, its setup.test.sql or the code they call ran COMMIT, on PostgreSQL COMMIT or ROLLBACK, and then came the error below. ...
```

To find it, DbLive leaves a mark in the transaction of every test. On SQL Server it is an empty temporary table, `#dblive_transaction`: a rollback removes it, a commit keeps it. On PostgreSQL it is the savepoint `dblive_test`. Under a savepoint `pg_export_snapshot()` does not work, so a test cannot call it.

When a test does catch the error, the procedure must not end a transaction it did not open. Inside a transaction of its caller it rolls back to a savepoint of its own:

```sql
create or alter proc dbo.AddOrder
    @Id int
as
begin
    declare @trancount int = @@trancount;
    begin try
        if @trancount = 0 begin transaction;
        else save transaction AddOrder;

        insert into dbo.Orders (Id) values (@Id);
        if @Id < 0 throw 50000, 'Id must be positive.', 1;

        if @trancount = 0 commit;
    end try
    begin catch
        -- a doomed transaction (xact_state() = -1) can only be rolled back as a whole
        if xact_state() = -1 or (xact_state() = 1 and @trancount = 0) rollback;
        else if xact_state() = 1 rollback transaction AddOrder;
        throw;
    end catch
end
```

An error that dooms the transaction (any run-time error with `XACT_ABORT ON`, a failed conversion) cannot be rolled back to a savepoint, so a test that catches such an error still fails. When nothing rolled the transaction back, the message is:

```text
The test, its setup.test.sql or the code they call caught an error after which SQL Server allows only a rollback of the whole transaction: ...
```

State such an error with `expect`.

The same message comes when a procedure catches such an error and goes on in the transaction, for example writes it to a log table. SQL Server then raises error 3930 or 3931, `The current transaction cannot be committed and ...`, whatever error the procedure caught. A test cannot expect it: such a test would pass on any error. Do not catch the error in the procedure. It reaches the caller, and your application writes the log.

On PostgreSQL a procedure cannot end the transaction of its caller: `ROLLBACK` or `COMMIT` in it fails with `invalid transaction termination`, and so does the test.

#### Msg 266 in a test

SQL Server raises error 266 when a procedure returns with another `@@trancount` than it was called with:

```text
Transaction count after EXECUTE indicates a mismatching number of BEGIN and COMMIT statements. Previous count = 1, current count = 0.
```

A procedure that rolls back and does not rethrow its error gets it only in a test. The test calls it inside a transaction, so the count goes from 1 to 0; your application calls it without one. DbLive skips this error: `expect` is compared with the next one, and without a next one the test fails with `The transaction of the test ended before the test did: ...`.

DbLive cannot hide it from your code. A `try` around the call, in the test or in the code under test, catches Msg 266, and the code goes another way than in the application. It also fails the test when it comes before the `expect` result set and another error follows. In both cases let the procedure roll back to a savepoint of its own, as above.

### Code that leaves a transaction open

On SQL Server a procedure that returns between `begin transaction` and `commit` on some path leaves `@@trancount` higher than it found it. SQL Server fails it with Msg 266, in your application and in a test. DbLive compares `@@trancount` before and after `setup.test.sql` and the test, and the test fails. Msg 266 follows the message:

```text
The test left a transaction open: the test, its setup.test.sql or the code they call ran BEGIN TRANSACTION without COMMIT, ...
```

A `begin transaction` without `commit` in the test itself fails it the same way, without Msg 266. When one procedure begins a transaction and another one commits it, nothing is left open, but the test fails with Msg 266 as your application does. A balanced `begin transaction ... commit` is fine: the transaction of the test is rolled back as usual. On PostgreSQL `BEGIN` inside the transaction of a test is only a warning.

### Code that runs as another user

A test runs as the owner of the test database, who may do everything. To check that your application has the rights it needs, run the code as a user with only those rights. On SQL Server:

```sql
create user TestApplication without login;
grant execute on dbo.AddOrder to TestApplication;

select 'error' as expect, 'Id must be positive.' as message;
exec ('exec dbo.AddOrder @Id = -1') as user = 'TestApplication';
```

The user is gone after the test, with everything else that it created.

`exec ('...') as user = '...'` goes back to the user of the test by itself, also after an error. With `execute as user = '...'` the test has to go back itself, with `revert`. A test or a `setup.test.sql` that ends without an error and does not go back fails:

```text
The script did not go back to its user: it ran EXECUTE AS without REVERT. ...
```

SQL Server raises no error for a missing `revert`. It ends the session when the next test gets it, so without this check another test would fail. When the test ends with an error, also with the one it expects, DbLive goes back to the user itself: the error may have skipped the `revert`.

## Running tests in Visual Studio and CI (xUnit)

`DbLive.xunit.v3` turns every SQL test file into an xUnit v3 test case. There is no DbLive package for xUnit v2 ([Coming from DbLive.xunit](#coming-from-dblivexunit-xunit-v2)). For a new solution, `dotnet new dblive` creates the SQL project together with this test project, its fixture and both test classes ([Getting Started](../gettingstarted.md#with-the-template)). To add the tests to an existing SQL project, create a test project next to it (here `MyDb`) and reference it. Run the commands in the folder that contains the project folder `MyDb`, not inside it (after [Getting Started](../gettingstarted.md), `cd ..` first): a project created inside `MyDb` becomes part of it, because the SDK compiles every `.cs` file under the project folder, and `MyDb` stops building.

```bash
dotnet new xunit -n MyDb.Tests
dotnet remove MyDb.Tests package xunit                       # xUnit v2
dotnet add MyDb.Tests package xunit.v3.mtp-off               # xUnit v3
dotnet add MyDb.Tests reference MyDb
dotnet add MyDb.Tests package DbLive.xunit.v3
dotnet add MyDb.Tests package DbLive.Testcontainers.MSSQL   # SQL Server in Docker
dotnet sln add MyDb.Tests                                    # when the folder has a solution file (Visual Studio creates one)
```

- The `xunit` template of the .NET SDK creates an xUnit v2 project with `Microsoft.NET.Test.Sdk`, `xunit` and `xunit.runner.visualstudio`; the second and third command move it to xUnit v3. `Microsoft.NET.Test.Sdk` makes the project an executable, which xUnit v3 requires.
- `xunit.v3.mtp-off` is xUnit v3 for `dotnet test` in its default mode, VSTest. The package `xunit.v3` works too, but since 4.0 it runs on Microsoft.Testing.Platform v2: on the .NET 10 SDK or later, `dotnet test` then fails with "Testing with VSTest target is no longer supported by Microsoft.Testing.Platform", unless `global.json` turns on the Microsoft.Testing.Platform mode (`{ "test": { "runner": "Microsoft.Testing.Platform" } }`). A solution that also has xUnit v2 test projects needs VSTest. This comes from xUnit and the .NET SDK; DbLive works in both modes.
- `DbLive.xunit.v3` needs xUnit v3 3.0.0 or later. An older `xunit.v3` restores with the warning `NU1608: ... xunit.v3.core 2.0.3 requires xunit.v3.extensibility.core (= 2.0.3) but version xunit.v3.extensibility.core 3.0.0 was resolved`, and `dotnet test` then finds no test in the project and passes. Update the `xunit.v3` package.
- For PostgreSQL in Docker, add `DbLive.Testcontainers.PostgreSQL`. To test against a server you run, add the provider package (`DbLive.MSSQL` or `DbLive.PostgreSQL`) instead and use its builder from the table below.

### 1. A fixture builder

The builder gives the fixture its database. Each builder takes the SQL project assembly and gives every fixture a new database with a random name (`DbLive--<guid>` on SQL Server, `dblive--<guid>` on PostgreSQL), so fixtures that run in parallel never share a database:

| Builder | Package (namespace `DbLive.MSSQL` / `DbLive.PostgreSQL`) | Database |
|---------|---------|----------|
| `MsSqlContainerFixtureBuilder(project, image?)` | `DbLive.Testcontainers.MSSQL` | SQL Server in Docker |
| `PostgreSqlContainerFixtureBuilder(project, image?)` | `DbLive.Testcontainers.PostgreSQL` | PostgreSQL in Docker |
| `MsSqlFixtureBuilder(project, connectionString)` | `DbLive.MSSQL` | A SQL Server you run |
| `PostgreSqlFixtureBuilder(project, connectionString)` | `DbLive.PostgreSQL` | A PostgreSQL server you run |

```csharp
// SQL Server in Docker
new MsSqlContainerFixtureBuilder(Assembly.Load("MyDb"))

// Without Docker, a local server; the database name in the connection string is replaced
new MsSqlFixtureBuilder(Assembly.Load("MyDb"), "Server=localhost;Database=master;Trusted_Connection=True;TrustServerCertificate=True;")
```

- `Assembly.Load("MyDb")` loads the SQL project by its assembly name, so the test project must reference it. A type from it works too: `typeof(MyDbMarker).Assembly`.
- The container builders start one container per test process with [Testcontainers](https://dotnet.testcontainers.org/): `dotnet test` runs each test project in a process of its own, with a container of its own. The first fixture starts it; fixtures that start at the same time wait for that start and share the container. Testcontainers removes it when the process ends, unless its resource reaper is turned off (`TESTCONTAINERS_RYUK_DISABLED=true`, set on some CI runners). Docker must be running.
- With `MsSqlFixtureBuilder` and `PostgreSqlFixtureBuilder` the fixture drops its database at the end of the tests. A test run that stops before that, in the debugger, by Ctrl+C or by a crash, leaves the database on the server, and nothing removes it later. Find such databases when no tests run, and drop them: `select name from sys.databases where name like 'DbLive--%';` (PostgreSQL: `select datname from pg_database where datname like 'dblive--%';`).
- The default images are `mcr.microsoft.com/mssql/server:2025-latest` and `postgres:19`. A new major version of the database engine in them comes only in a major DbLive release (see [Versioning](../versioning.md)). Pass another image as the second argument: `new PostgreSqlContainerFixtureBuilder(project, "postgres:17")`. Each image gets its own container.
- For a database set up in another way (a server from the configuration, a container with other options), implement `IDbLiveFixtureBuilder` (namespace `DbLive`). `GetBuilderAsync()` returns a new `DbLiveBuilder` with the provider, the connection string of a new database and the project. It is called once per fixture and once more for each [migration test](migration-tests.md), so every call must give another builder and another database name: a migration test that gets the same one again fails with `InvalidOperationException` and drops nothing. The fixture, the test or the deployment test disposes the builder at the end, so never return a shared one. `GetProjectAssembly()` returns the SQL project assembly; test discovery reads the tests from it. The ready-made builders are a few lines each, for example [MsSqlFixtureBuilder](https://github.com/zacoders/DbLive/blob/main/src/DbLive.MSSQL/MsSqlFixtureBuilder.cs).

### 2. SQL tests: `[SqlFact]`

```csharp
using DbLive.MSSQL;
using DbLive.Testing;
using DbLive.xunit;
using System.Reflection;
using Xunit;

public class MyDbTestFixture()
    : DbLiveTestFixture(new MsSqlContainerFixtureBuilder(Assembly.Load("MyDb")), dropDatabaseOnComplete: true);

public class SqlTests(ITestOutputHelper output, MyDbTestFixture fixture)
    : IClassFixture<MyDbTestFixture>
{
    [SqlFact]
    public async Task Sql(string testFileRelativePath)
    {
        TestRunResult result = await fixture.Tester.RunTestAsync(output.WriteLine, testFileRelativePath);
        Assert.True(result.IsSuccess, result.ErrorMessage);
    }
}
```

- `[SqlFact]` reads the SQL tests of the project of the class fixture: the `IClassFixture<T>` of the test class whose `T` derives from `DbLiveTestFixture`. The fixture must not be abstract and must have a public parameterless constructor. A class without such a fixture, with two, or with one that does not fit gets one failing test, named after the test method, that says what is wrong and shows an example.
- The fixture deploys the project once per test class (migrations, code and breaking changes, no tests) into a fresh database and drops it at the end if `dropDatabaseOnComplete` is true. The drop ends the sessions still open in the database, also the idle connections of the pool. On SQL Server it kills them first when the login may (`VIEW SERVER STATE` and `ALTER ANY CONNECTION`, as `sa` of a container); otherwise `single_user with rollback immediate` ends them, and the drop takes about 3 seconds longer. On Azure SQL Database it runs `drop database` alone: Azure SQL Database has no `single_user`, and its drop ends the sessions itself.
- With `dropDatabaseOnComplete: false` the database stays on the server, with the deployed objects and the rows that the deployment wrote. You can connect to it (`fixture.ConnectionString`) and run the script of a test by hand. It does not show the data of a failed test: the transaction of a test is rolled back. The option helps only on a server of your own (`MsSqlFixtureBuilder`, `PostgreSqlFixtureBuilder`), because a container is removed when the test process ends. Drop the database when you are done.
- `fixture.ConnectionString` is the connection string of that database, for [C# tests on the test database](#c-tests-on-the-test-database).
- Each SQL file appears in Test Explorer under its relative path; "Go to source" opens the `.sql` file (it needs the project folder that the [DbLive package](../project/index.md#embedding-the-scripts) records in the SQL project's assembly).
- The tests read the scripts embedded in the SQL project's dll. Test Explorer and `dotnet test` build before running, so changed scripts are picked up; new test files appear after a build.
- An error in the project, for example a file outside the [project folders](../project/structure.md#folders), appears as one failing test named after the test method, "Exception during discovery", with the error. When the fixture deploys the project before that and fails with the same error, the test reports that the class fixture threw in `InitializeAsync`, with the error.

![Visual Studio Tests](../visual-studio-tests.png)

### Run one test

While you work on one procedure, run only its tests. The filter takes a part of the path of the test file, in any case:

```bash
dotnet test --filter "DisplayName~GetUser"
```

- The fixture still deploys the whole project into a new database, so the test runs against the scripts as they are now.
- Do not add `--no-build` after you changed a script: the scripts are embedded in the dll of the SQL project, and the test would run the old ones.
- When no test matches the filter, `dotnet test` prints `No test matches the given testcase filter` and exits with 0, as after a successful run. In a script or for an AI agent, make it an error: `dotnet test --filter "DisplayName~GetUser" -- RunConfiguration.TreatNoTestsAsError=true`. On Microsoft.Testing.Platform the filter is the same, and the exit code is 8 without that option.
- On [MSTest](#mstest) the property is `Name`: `dotnet test --filter "Name~GetUser"`. `DisplayName` finds no test there.

### Migration tests

The tests in `Migrations` are test cases of `[SqlFact]` too, in no fixed order with the others. Each deploys a new database of its own: see [Migration Tests](migration-tests.md).

### Deployment tests

`[SqlDeployFact]` deploys the project to an empty database the way production does (the release, the breaking phase, the breaking phase again) and checks that the second breaking deployment does not change the schema. It takes the same fixture builders: [Deployment Tests](deployment-tests.md).

### Coming from DbLive.xunit (xUnit v2)

The package `DbLive.xunit`, for xUnit v2, was removed in DbLive 3.0.0. Replace it when you update the other DbLive packages. Its last version, 2.0.0, does not work next to them: the project restores and builds without a warning, and every test of the package fails with `System.MethodAccessException: Attempt by method 'DbLive.xunit. ...`.

Move the test project with the SQL tests to xUnit v3. Other test projects of the solution can stay on xUnit v2: with `xunit.v3.mtp-off` both run in one `dotnet test`.

1. In the `.csproj`, replace the package `xunit` with `xunit.v3.mtp-off` (or `xunit.v3`, see [above](#running-tests-in-visual-studio-and-ci-xunit)) and `DbLive.xunit` with `DbLive.xunit.v3`, and set `<OutputType>Exe</OutputType>`: an xUnit v3 test project is an executable.
2. In the code, remove `(TestFixture = typeof(...))` from `[SqlFact]` and `using Xunit.Abstractions;`. The names of the types and the namespace `DbLive.xunit` are the same.
3. For your other tests in that project, follow the [migration guide of xUnit](https://xunit.net/docs/getting-started/v3/migration).

To stay on xUnit v2, remove `DbLive.xunit` and use the types of `DbLive.Testing` in test classes of your own, as in [another test framework](#sql-tests-in-another-test-framework): `DbLiveTestDatabase` in a class fixture, `DbLiveSqlTests.Get` as the `MemberData` of a `[Theory]`, `DbLiveDeploymentTest.RunAsync` in a `[Fact]`.

## SQL tests in another test framework

`[SqlFact]` and `[SqlDeployFact]` need xUnit v3. With another test framework (NUnit, MSTest, TUnit, xUnit v2), the types of the namespace `DbLive.Testing` in the `DbLive` package do the same work in test classes of your own, with the same [fixture builders](#1-a-fixture-builder). `DbLive.xunit.v3` is built on them. For MSTest, take the ready recipe [below](#mstest).

| Type | What it does |
|------|--------------|
| `DbLiveDeploymentTest.RunAsync(fixtureBuilder, writeLine, dropDatabaseOnComplete)` | The [deployment test](deployment-tests.md), in one test: a new database, three deployments, all SQL tests after the release and after the breaking phase, the schema check. |
| `DbLiveSqlTests.Get(assembly)` | The SQL tests of the project, one `SqlTestInfo` per file, also the [tests of the migrations](migration-tests.md): the test cases of a data-driven test. Reads the dll of the SQL project and needs no database. |
| `DbLiveTestDatabase.DeployAsync(fixtureBuilder, dropDatabaseOnDispose)` | A new database for a test class, deployed once (migrations, code and breaking changes, no tests). `Tester.RunTestAsync` runs one SQL test on it, or a test of a migration in one more new database; `ConnectionString` is for [C# tests](#c-tests-on-the-test-database), `DisposeAsync` drops it. |

```csharp
using DbLive.MSSQL;
using DbLive.Testing;

IDbLiveFixtureBuilder fixtureBuilder = new MsSqlContainerFixtureBuilder(typeof(MyDbMarker).Assembly);

// The deployment test, in one test. Drops its database at the end.
await DbLiveDeploymentTest.RunAsync(fixtureBuilder, Console.WriteLine, dropDatabaseOnComplete: true);

// Every SQL test as a test case of its own.
// The test cases, in the data source of a data-driven test:
IReadOnlyList<SqlTestInfo> testCases = DbLiveSqlTests.Get(typeof(MyDbMarker).Assembly);

// In the setup of the test class:
DbLiveTestDatabase database = await DbLiveTestDatabase.DeployAsync(fixtureBuilder, dropDatabaseOnDispose: true);

// In a test case: assert that result.IsSuccess is true, with result.ErrorMessage as the message.
TestRunResult result = await database.Tester.RunTestAsync(Console.WriteLine, testCase.RelativePath);

// In the cleanup of the test class:
await database.DisposeAsync();
```

- `Console.WriteLine` stands for the output of the test in your framework, for example `TestContext.WriteLine` in MSTest and NUnit. The deployment test writes the log of DbLive there. A builder of your own logs there with `LogTo`: `builder.LogTo(TestContext.WriteLine)`.
- Create the test database in the setup of the test class (`[ClassInitialize]` in MSTest, `[OneTimeSetUp]` in NUnit) and dispose it in its cleanup. Test classes that run in parallel each get a database of their own.
- Name each test case by `RelativePath`, the path of the test file (`Tests/Orders/select-order.test.sql`). `SourceFilePath` is the `.sql` file in the SQL project, for a framework that can open the source of a test.
- When the deployment fails, `DeployAsync` drops the database and throws the error of the deployment.
- Do not catch an exception of `DbLiveSqlTests.Get`: an error in the project, such as a file outside the [project folders](../project/structure.md#folders), must fail the test run instead of leaving it with no SQL tests.
- With `MsSqlFixtureBuilder` and `PostgreSqlFixtureBuilder`, a test run that stops before the drop leaves its database on the server, as with xUnit (see [A fixture builder](#1-a-fixture-builder)).

### MSTest

There is no DbLive package for MSTest: the test project has the classes below. They give what `[SqlFact]` and `[SqlDeployFact]` give on xUnit: one test case per SQL file, a new database per test class, the deployment test, the output of DbLive in the test output. One thing is missing: "Go to source" does not open the `.sql` file, because MSTest has one source location per test method.

```bash
dotnet new mstest -n MyDb.Tests
dotnet add MyDb.Tests reference MyDb
dotnet add MyDb.Tests package DbLive.Testcontainers.MSSQL   # SQL Server in Docker
dotnet sln add MyDb.Tests                                    # when the folder has a solution file
```

Run the commands in the folder that contains `MyDb`, as [for xUnit](#running-tests-in-visual-studio-and-ci-xunit). Then change `MethodLevel` to `ClassLevel` in the `MSTestSettings.cs` that the template created, and add the two test classes:

```csharp
// MSTestSettings.cs
[assembly: Parallelize(Scope = ExecutionScope.ClassLevel)]
```

```csharp
using DbLive.MSSQL;
using DbLive.Testing;
using System.Reflection;

/// <summary>Every SQL test file of MyDb is a test case of its own, named after its path.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class SqlTestFilesAttribute : Attribute, ITestDataSource
{
    public IEnumerable<object?[]> GetData(MethodInfo methodInfo)
        => DbLiveSqlTests.Get(Assembly.Load("MyDb")).Select(test => new object?[] { test.RelativePath });

    public string? GetDisplayName(MethodInfo methodInfo, object?[]? data) => (string?)data?[0];
}

[TestClass]
public class SqlTests
{
    private static DbLiveTestDatabase? _database;

    public TestContext TestContext { get; set; } = null!;

    [ClassInitialize]
    public static async Task DeployAsync(TestContext _)
        => _database = await DbLiveTestDatabase.DeployAsync(
            new MsSqlContainerFixtureBuilder(Assembly.Load("MyDb")),
            dropDatabaseOnDispose: true);

    [ClassCleanup]   // MSTest 3: [ClassCleanup(ClassCleanupBehavior.EndOfClass)]
    public static async Task DropAsync()
    {
        // null when the deployment failed: MSTest runs the cleanup then too.
        if (_database is not null)
        {
            await _database.DisposeAsync();
        }
    }

    [TestMethod]
    [SqlTestFiles]
    public async Task Sql(string testFileRelativePath)
    {
        TestRunResult result = await _database!.Tester.RunTestAsync(TestContext.WriteLine, testFileRelativePath);
        Assert.IsTrue(result.IsSuccess, result.ErrorMessage);
    }
}
```

The [deployment test](deployment-tests.md):

```csharp
using DbLive.MSSQL;
using DbLive.Testing;
using System.Reflection;

[TestClass]
public class DeploymentTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public Task ReleaseDeploys() => DbLiveDeploymentTest.RunAsync(
        new MsSqlContainerFixtureBuilder(Assembly.Load("MyDb")),
        TestContext.WriteLine,
        dropDatabaseOnComplete: true);
}
```

- `ClassLevel` runs the test classes in parallel, each on its own database, and the SQL tests of a class one at a time. With `MethodLevel`, which `dotnet new mstest` writes, the SQL tests of the class run in parallel on one database and can fail with deadlocks. To keep `MethodLevel` for the other tests of the project, put `[DoNotParallelize]` on `SqlTests`.
- A `.runsettings` file with `<Parallelize>` in its `<MSTest>` section overrides the `Parallelize` attribute. With `<Scope>MethodLevel</Scope>` in it the SQL tests fail with deadlocks again, often only in the IDE, because `dotnet test` does not use the file unless it is told to. Write `ClassLevel` there too, or remove the section. `[DoNotParallelize]` on `SqlTests` works with such a file as well.
- Use an attribute of your own, as above, and not `[DynamicData]`. When the project has an error, such as a file outside the [project folders](../project/structure.md#folders), the test fails with the message of DbLive; with `[DynamicData]` it says only "Exception has been thrown by the target of an invocation".
- On MSTest 3 write `[ClassCleanup(ClassCleanupBehavior.EndOfClass)]`: without it, the databases of all test classes stay until the end of the test run. MSTest 4 always cleans up at the end of the class and has no `ClassCleanupBehavior`.
- A SQL project without any SQL test fails this test on MSTest: "Property or method GetData on SqlTestFilesAttribute returns empty IEnumerable<object[]>".
- To [run one test](#run-one-test), filter by `Name`: `dotnet test --filter "Name~GetUser"`.
- For PostgreSQL or a server you run, change the [fixture builder](#1-a-fixture-builder).

The project [DemoMSSQL.MSTest.Tests](https://github.com/zacoders/DbLive/tree/main/src/Demo/DemoMSSQL.MSTest.Tests) has these classes.

### Running the tests with code of your own

To run all SQL tests without a test framework, for example in a console app, create a new database, deploy to it, run the tests and drop it. `DbLiveTestDatabase` does it with any [fixture builder](#1-a-fixture-builder):

```csharp
using DbLive;
using DbLive.MSSQL;
using DbLive.Testing;
using System.Reflection;

IDbLiveFixtureBuilder fixtureBuilder = new LoggingFixtureBuilder(
    new MsSqlContainerFixtureBuilder(typeof(MyDbMarker).Assembly));

await using DbLiveTestDatabase database =
    await DbLiveTestDatabase.DeployAsync(fixtureBuilder, dropDatabaseOnDispose: true);

await database.Tester.RunAllTestsAsync();

// The ready-made fixture builders log nothing. With the log you see why a test failed.
public class LoggingFixtureBuilder(IDbLiveFixtureBuilder fixtureBuilder) : IDbLiveFixtureBuilder
{
    public async Task<DbLiveBuilder> GetBuilderAsync() => (await fixtureBuilder.GetBuilderAsync()).LogToConsole();

    public Assembly GetProjectAssembly() => fixtureBuilder.GetProjectAssembly();
}
```

!!! warning "Only in a temporary database"
    Do not run SQL tests in a database that stays, such as a local, a QA or a production database. A test is rolled back, but [rows that the code commits](#code-that-rolls-back-the-transaction) stay there for good. On SQL Server an error handler that rolls back and then writes a row to a log table, as in older code, adds a row in every run, also when the test passes.

`DbLiveBuilder.CreateTester()` gives a tester for the database of the connection string, whichever it is. With it, create a new database and drop it after the tests yourself.

`RunAllTestsAsync` does not deploy. Do not call it in a production deployer. It does not run the [tests of the migrations](migration-tests.md), which need a new database each, and logs how many there are.

On SQL Server, C# tests in the same process that connect with the same connection string can get a connection of DbLive from the pool at the isolation level of the last SQL test (`Serializable` by default): SQL Server does not reset the level of a pooled connection. Give DbLive another `Application Name` (see [A deployer](../deployment/index.md#a-deployer)).

Before the first test, `RunAllTestsAsync` checks the connection string and the database, and runs no test if a check fails:

- The call is not inside a `TransactionScope` of your code: DbLive runs each test in a transaction of its own and rolls it back. Otherwise `NotSupportedException` before any connection.
- Connection pooling and enlistment are on, as by default, and on SQL Server `MultipleActiveResultSets` is off. Otherwise `NotSupportedException` before any connection (see [A deployer](../deployment/index.md#a-deployer)).
- The database exists. Otherwise `DatabaseNotFoundException`, which names the database and the server.
- The DbLive tables exist. Otherwise `DatabaseNotDeployedException`: the project was never deployed there, or the connection string points to another database.
- The database does not require a newer DbLive. Otherwise `DatabaseRequiresNewerDbLiveException`: a newer DbLive has deployed it (see [The DbLive version a database requires](../deployment/index.md#the-dblive-version-a-database-requires)).
- The [ProjectId](../features/project-id.md) matches. The check only compares: with a `ProjectId` in `settings.json`, a database with another value or with none fails with `ProjectIdMismatchException`. A deployment of the project stores the value, so this stops only tests run against a database the project was not deployed to.
- The isolation levels in `settings.json` are supported by the database engine, as at the start of a deployment.

Each result goes to the log with the relative path of the test (`PASSED: Tests/Orders/select-orders.test.sql`, or `FAILED: ...` with the reason); nothing is saved in the database. If any test fails, `RunAllTestsAsync` throws `UnitTestsFailedException` after all tests have run, so the calling test fails and a console app exits with a non-zero code. Its message names the failed tests (the first ten); it has `FailedCount`, `TotalCount` and `FailedTests` (relative paths of all failed test files).

## C# tests on the test database

A SQL test is one session in one transaction. Two kinds of tests need C#:

- the data access code of your application against the deployed procedures: the names of the parameters, the names and the types of the columns as C# reads them;
- two sessions at the same time: two workers that take a job from one queue, two inserts of the same key.

`ConnectionString` of the fixture connects to the database that the fixture deployed. Put these tests in a test class of their own, with the same fixture type: xUnit creates a fixture for each test class, so the class gets a new database of its own.

```csharp
public class OrderRepositoryTests(MyDbTestFixture fixture) : IClassFixture<MyDbTestFixture>
{
    [Fact]
    public async Task Added_order_is_read_back()
    {
        OrderRepository orders = new(fixture.ConnectionString);   // the data access class of your application

        int orderId = await orders.AddAsync(customerId: 101, total: 19.80m);

        Assert.Equal(19.80m, (await orders.GetAsync(orderId)).Total);
    }
}
```

In another test framework it is `ConnectionString` of [`DbLiveTestDatabase`](#sql-tests-in-another-test-framework).

### A test with two sessions

Two workers must not get the same job, and the second must not wait for the first:

```sql
create or alter proc dbo.TakeJob
as
    set nocount on;

    update top (1) dbo.Job with (rowlock, updlock, readpast)
    set TakenUtc = sysutcdatetime()
    output inserted.JobId
    where TakenUtc is null;
```

The test opens two connections and keeps the transaction of the first one open:

```csharp
using Microsoft.Data.SqlClient;
using System.Data;
using Xunit;

public class JobQueueTests(MyDbTestFixture fixture) : IClassFixture<MyDbTestFixture>
{
    [Fact]
    public async Task Two_workers_take_different_jobs()
    {
        CancellationToken cancellation = TestContext.Current.CancellationToken;

        await using SqlConnection worker1 = new(fixture.ConnectionString);
        await using SqlConnection worker2 = new(fixture.ConnectionString);
        await worker1.OpenAsync(cancellation);
        await worker2.OpenAsync(cancellation);

        await using SqlCommand addJobs = new("insert into dbo.Job (Name) values ('first'), ('second');", worker1);
        await addJobs.ExecuteNonQueryAsync(cancellation);

        // The first worker still works on its job: its transaction stays open until the end of the test.
        await using SqlTransaction transaction = worker1.BeginTransaction();
        await using SqlCommand take1 = new("dbo.TakeJob", worker1, transaction) { CommandType = CommandType.StoredProcedure };
        await using SqlCommand take2 = new("dbo.TakeJob", worker2) { CommandType = CommandType.StoredProcedure };

        int job1 = Assert.IsType<int>(await take1.ExecuteScalarAsync(cancellation));
        int job2 = Assert.IsType<int>(await take2.ExecuteScalarAsync(cancellation));

        Assert.NotEqual(job1, job2);
    }
}
```

Without `readpast` the second worker waits for the first one, and the test fails when the command times out, after 30 seconds by default.

### What differs from a SQL test

- **Nothing rolls a C# test back.** What it commits stays in the database of its test class: the other tests of the class see it, and so do the SQL tests when `[SqlFact]` is in the same class. That is why the C# tests have a class of their own. Within the class, let each test use rows of its own.
- **SQL Server: the isolation level of the connection.** SQL Server keeps the isolation level of a pooled connection, and the C# tests share the connection pool with the deployment. A connection from the pool is at the `TransactionIsolationLevel` of [settings.json](../project/configuration.md), or at a level that a script set; a new connection is at `READ COMMITTED`. With the default, `ReadCommitted`, you have nothing to do. With another level, or with SQL tests in the same class (`Serializable` by default), give the C# tests a pool of their own, as your application has:

    ```csharp
    string connectionString = new SqlConnectionStringBuilder(fixture.ConnectionString) { ApplicationName = "MyApp" }.ConnectionString;
    ```

    Otherwise the two sessions of a test can run at different levels. The procedure above fails at `Serializable`: "You can only specify the READPAST lock in the READ COMMITTED or REPEATABLE READ isolation levels."

The demo projects have such tests: [OrderProceduresTests](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL.Tests/OrderProceduresTests.cs) (SQL Server) and [InvoiceProceduresTests](https://github.com/zacoders/DbLive/blob/main/src/Demo/Demo.PostgreSQL.Chinook.Tests/InvoiceProceduresTests.cs) (PostgreSQL).
