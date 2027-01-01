# Migration Tests

A migration that moves or changes existing rows is tested on rows prepared for it: the data in the schema before the migration, then the migration, then the check. Write such a test for every migration that has an `update`, a `delete` or an `insert ... select`.

No other test checks it. Every test database is new, so the migrations run on empty tables, where any `insert ... select` passes, and the [SQL tests](index.md) insert their rows after all migrations. A mistake in a procedure is fixed by the next release. Rows that a migration left out are lost once the [breaking script](../deployment/breaking-changes.md) has dropped the old column.

## Write a test

A test is two files next to the migration, bound to it by the version number:

```text
Migrations/
  007.migration.sql
  007.breaking.sql
  007.setup.test.sql                        the data, for all tests of version 7
  007.phones-moved.test.sql                 a test
  007.old-app-writes-are-synced.test.sql    another test on the same data
```

The migration moves the phones to a table of their own, and its breaking script drops the old column:

```sql
-- 007.migration.sql
create table dbo.PersonPhones (PersonId int not null, Phone nvarchar(20) not null);
go
insert into dbo.PersonPhones (PersonId, Phone)
select PersonId, Phone from dbo.Person where IsActive = 1;
```

The setup runs **before** the migration, so it uses the columns that the tables have there. Put rows into it that the migration could lose or fail on: a `null`, a duplicate, an inactive row, a row without its parent.

```sql
-- 007.setup.test.sql
insert into dbo.Person (PersonId, Name, Phone, IsActive)
values (1, 'Ann', '111', 1), (2, 'Bob', null, 1), (3, 'Eve', '333', 0);
```

The test runs **after** the migration. It is a SQL test with the usual [assertions](index.md#assertions):

```sql
-- 007.phones-moved.test.sql
select PersonId, Phone from dbo.PersonPhones;
select 'rows-unordered' as assert;
select * from (values (1, '111'), (3, '333')) v (PersonId, Phone);
```

The migration above has two mistakes, and all other tests pass with them. This test finds both:

1. It fails at the migration: `Cannot insert the value NULL into column 'Phone'`, the row of Bob.
2. With `and Phone is not null` added, it fails at the check: `Expected rows not found: 1`, the row of Eve, whom `IsActive = 1` leaves out.

With `where Phone is not null` it passes.

## Run it

`[SqlFact]` runs these tests as test cases of their own, among the other SQL tests: the test framework decides the order. The test project needs no new C#, on [xUnit](index.md#2-sql-tests-sqlfact) and with the [MSTest recipe](index.md#mstest).

```bash
dotnet test --filter "DisplayName~Migrations/007"     # the tests of version 7
dotnet test --filter "DisplayName!~Migrations/"       # all tests but those of the migrations
```

On MSTest the property is `Name`.

Each test gets a new database from the fixture builder of the test class:

1. The earlier versions are deployed, as an earlier release: BeforeDeploy, the migrations below version 7, then all their breaking scripts.
2. `007.setup.test.sql` runs and is committed. On SQL Server it may use `GO`.
3. Version 7 is deployed as in production, with its [settings file](../project/configuration.md#item-settings), also with `"TransactionWrapLevel": "None"`. Its breaking script does not run.
4. The test runs in a transaction that is rolled back.
5. The database is dropped. With `dropDatabaseOnComplete: false` it stays, and the output of the test has its name.

A test takes as long as a deployment of the migrations: with 10 small migrations about 1 s on SQL Server and 0.3 s on PostgreSQL, with 300 about 6 s and 3 s (measured in Docker).

A deployment never runs these tests. `RunAllTestsAsync` and the [deployment test](deployment-tests.md) do not run them either, because they work on one deployed database; the log says how many tests were left out.

## Rules

- **One setup per version, and any number of tests.** A test without a setup, a setup without a test and two setups of one version are errors.
- **The names are fixed**: `<version>.setup.test.sql` and `<version>.<name>.test.sql`, without a dot in the name (see [File names](../project/structure.md#file-names)). A name that only looks like one, such as `007.setup.tests.sql`, is an error with the right name in its message, so that test data never runs as a migration.
- **The number binds the files, not the folder**: `7.phones-moved.test.sql` in any subfolder of `Migrations` belongs to `007.migration.sql`.
- **The code of the project is not deployed**: no code objects, no breaking scripts of the Code folder, no AfterDeploy. A trigger in `Code` does not fire during the migration.
- **Rows that earlier migrations insert are there too.** Give your rows ids of their own, and select only them in the test.
- **The tables that a foreign key points to need their rows too.** Insert them in the setup, or switch the key off there (`alter table dbo.Orders nocheck constraint all` on SQL Server).
- **See the test of a copy fail once.** Take the copy out of the migration and run the test. A test that still passes checks nothing.
- **Edit or delete the tests at any time**, also after the migration was applied: they have no checksum, and DbLive writes nothing about them to the database. Once every production database has the migration, the test can be deleted.

## Test the sync triggers

An [expand/contract](../deployment/zero-downtime.md) migration has triggers that keep the old column and the new table equal while the previous and the new application run. A migration test is the place to check them. A SQL test in `Tests` cannot, because it also runs after the breaking phase, where the old column is gone. Write a test for each direction, as DemoMSSQL does:

- The previous application writes the old column, the test reads the new table: [007.old-app-updates-are-synced.test.sql](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Migrations/007.old-app-updates-are-synced.test.sql), [007.old-app-inserts-are-synced.test.sql](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Migrations/007.old-app-inserts-are-synced.test.sql).
- The new application writes the new table, the test reads the old column: [007.new-app-updates-are-synced.test.sql](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Migrations/007.new-app-updates-are-synced.test.sql), [007.new-app-inserts-are-synced.test.sql](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Migrations/007.new-app-inserts-are-synced.test.sql). Without this direction the previous application does not see the new phones, also after a rollback.
- The previous application deletes a row, when the column moves to another table: the test checks that nothing of it stays in the new table: [007.old-app-deletes-are-synced.test.sql](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Migrations/007.old-app-deletes-are-synced.test.sql).

On SQL Server a trigger runs with the permissions of the application, and a test with those of the owner of the database. When the application may only execute procedures, write as such a user in one more test: [007.execute-permission-is-enough.test.sql](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Migrations/007.execute-permission-is-enough.test.sql).

## When a test fails

The first line of the message names the version and the step:

| The message | What failed |
|-------------|-------------|
| `The test of migration 7 failed before its data` | The deployment of the earlier versions, or one of their breaking scripts. |
| `The test of migration 7 failed at its data` | The setup. No file of the project has the schema before version 7, so the message lists the columns, foreign keys and checks of the tables that the setup names. |
| `The test of migration 7 failed at the migration` | The migration, on the rows of the setup. All tests of the version fail with the same error. |
| `The test of migration 7 failed at the check` | The assertion, or the script of the test. |

A migration that fails with `Invalid column name` on a column that exists in a new database reads something that the breaking script of an earlier version drops. See [With and without the earlier breaking scripts](../deployment/breaking-changes.md#with-and-without-the-earlier-breaking-scripts).

## What it does not show

- Data that nobody thought of. Run a complex move on a copy of production too.
- How long the migration takes and what it locks on a large table.
- What the breaking script does to the data: it does not run.
- A migration without a test runs on empty tables: a new `not null` column without a default passes there and stops the release in production.
