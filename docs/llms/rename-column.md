# DbLive: rename or move a column without downtime

> One file of the DbLive reference for AI agents. Read https://zacoders.github.io/DbLive/llms.txt first: it has the hard rules ("rule 14") and says when to open which file.
> Sections by file, `https://zacoders.github.io/DbLive/llms/<file>`: `code.md` 6, 7, 18.6; `csharp-api.md` 11.1, 11.2, 11.3, 11.4, 11.5; `database.md` 15, 16; `deployment.md` 10, 12, 18.8; `docker-image.md` 19; `exceptions.md` 17.1; `files-and-settings.md` 4, 9; `migrations.md` 5, 8.6, 18.3, 18.4, 18.7, 18.9; `project.md` 2, 3, 14, 18.1, 18.2, 18.10, 18.11; `rename-column.md` 18.5; `running-tests.md` 8.2; `test-failures.md` 17.2; `test-frameworks.md` 11.6, 13, 18.12; `writing-tests.md` 8.1, 8.3, 8.4, 8.5.

### 18.5 Rename or move a column (expand/contract)
1. Migration, one version. It adds the new column or table and a temporary trigger that keeps old and new in sync, and at its end it copies the existing rows in batches. It runs without a transaction (`"TransactionWrapLevel": "None"` in its settings file): in one transaction the first `alter table` or `create trigger` locks the table until the last row is copied. After a failure the next deployment runs the whole script again, so write each step so that it can run twice.
2. Tests of the migration, `<version>.setup.test.sql` and `<version>.<name>.test.sql` (Section 8.6): one of the copy, and for each application one of its updates and one of its inserts. In every other test the tables are empty, so a wrong copy passes, and step 4 drops the only copy of what it left out.
3. Code: new procedure versions (`..._v2`) use the new structure; old versions keep working (Section 18.6).
4. Breaking script of the same version, `<version>.breaking.sql`: drop the sync trigger and the old column. Drop the old procedure versions in breaking scripts next to their files (Section 6.1); they run before the migration breaking scripts, so a view or function of the old version that reads the old column is gone before the column is dropped.
5. Release: deploy `Default` → deploy the new app → drain the old app → deploy `Breaking`. Until `Breaking` runs, the previous application works on the new schema, so a rollback is a rollback of the application (Section 18.8). Run `Breaking` only when the release is confirmed.

**One migration, not several.** With the trigger in an earlier version it is on when the setup of the test runs: it fills the new column there, and the test passes without any copy.

**No statement that reads the whole table under a lock**, also not in the breaking script: the application waits as long as it reads, and that grows with the table. SQL Server, 2 million rows: `with check add constraint` and `with check check constraint` 0.5 s, an index built again without `online = on` 2.7 s, `alter column ... not null` 6 s. Use them for a small table only.

**Before the release, SQL Server:** a statement with `OUTPUT` and without `INTO` fails on a table with an enabled trigger (Msg 334), so the migration that creates the sync trigger breaks an application that runs such statements. Remove them in an earlier release, from the procedures too. EF Core 7 and later writes them by default: declare the trigger in the model of that earlier release, `modelBuilder.Entity<User>().ToTable(t => t.HasTrigger("TMP_Users_SyncFullName"))`.

The scripts below are copies of those in the demo projects of the DbLive repository, where tests run them.

**Example, SQL Server** (verified on SQL Server 2017 and 2025): migration 008 of DemoMSSQL. `dbo.Users.Name`, `nvarchar(128) not null` with the unique index `IDX_Users_Name`, becomes `FullName`. For a column without a unique index and for a nullable one see the changes below.

```json
// Migrations/008.migration.settings.json
{
  "TransactionWrapLevel": "none", // each batch of the copy commits on its own.
  "TransactionIsolationLevel": "ReadCommitted" // the project has serializable: its range locks also block new users.
}
```

```sql
-- Migrations/008.migration.sql
/*
    dbo.Users.Name becomes FullName
    * new column dbo.Users.FullName
    * and a data migration trigger, which keeps both columns equal
    * data migration to the new column

    No step blocks dbo.Users for long, whatever its size: a step changes only the metadata, or builds the index online,
    or locks one batch of rows.

    Runs without a transaction (008.migration.settings.json): in one transaction, alter table would lock dbo.Users,
    for reads too, until all names are copied. After a failure the next deployment runs the whole script again,
    so each step can run twice.
*/

if col_length('dbo.Users', 'FullName') is null

    alter table dbo.Users add
        FullName nvarchar(128) null
        -- Temporary: the new application inserts rows without Name. Its "not null" and its unique index are checked before
        -- the trigger below replaces the value, so the default is another one in every row.
      , constraint TMP_DF_Users_Name default newid() for Name
go

-- The filter: when the old application inserts rows, FullName is null until the trigger fills it,
-- and a unique index without the filter allows only one null.
-- Before the copy: the column is still empty, so the build only reads the table.
if not exists ( select *
                from sys.indexes
                where object_id = object_id('dbo.Users')
                  and name = 'UX_Users_FullName' )

    create unique index UX_Users_FullName
    on dbo.Users ( FullName )
    where FullName is not null
    with ( online = on ) -- Enterprise, Developer, Azure SQL. Without it nobody can write dbo.Users until the index is built
go

-- Temporary: keeps both columns equal while the old and the new application run
create or alter trigger dbo.TMP_Users_SyncFullName
on dbo.Users
after insert, update
as
    set nocount on;

    -- the updates below fire the trigger again in a database with RECURSIVE_TRIGGERS on: stop at the second call
    if trigger_nestlevel(@@procid) > 1 return;

    -- update() and not a comparison of the values: a change of case only is a change too
    if update(FullName) -- true for every insert, also of the old application
    begin
        -- the new application wrote FullName
        update u
        set Name = i.FullName
        from dbo.Users u
            join Inserted i on i.UserId = u.UserId
        where i.FullName is not null
           or exists ( select * from Deleted ); -- an update to null fails, as Name is not null

        -- the old application inserted a row without FullName
        update u
        set FullName = i.Name
        from dbo.Users u
            join Inserted i on i.UserId = u.UserId
        where i.FullName is null
          and not exists ( select * from Deleted );
    end
    else if update(Name) -- the old application changed Name
    begin
        update u
        set FullName = i.Name
        from dbo.Users u
            join Inserted i on i.UserId = u.UserId;
    end
go

-- Initial data migration: copies the existing names, 1000 users per batch.
-- No transaction: each batch commits on its own and locks only its rows.
-- Starts from the smallest id, not from 0: ids can be 0 or negative.
declare @FromId int = ( select min(UserId) from dbo.Users )
      , @ToId int
      , @RowCount int
      , @BatchSize int = 1000; -- keep it small, so that the locks do not escalate to the whole table

while 1 = 1
begin
    -- the last user of the batch
    select @ToId = max(UserId), @RowCount = count(*)
    from ( select top ( @BatchSize ) UserId
           from dbo.Users
           where UserId >= @FromId
           order by UserId
         ) b;

    -- A no-op update: it changes no name, but fires the trigger, which writes FullName.
    -- Not "set FullName = Name": the trigger would write Name again, and with the index on Name
    -- the copy and the updates of the running application deadlock.
    update dbo.Users
    set Name = Name
    where UserId >= @FromId
      and UserId <= @ToId
      and FullName is null; -- the other rows are copied already, by the trigger or by an earlier run of the script

    if @RowCount < @BatchSize break;

    -- this user is done, the next batch only starts from it
    set @FromId = @ToId;
end
go
```

```sql
-- Migrations/008.breaking.sql
/*
    Breaking Migration:
        * Removing Name column from Users table
        * Dropping the temporary data migration trigger

    Runs in one transaction and locks dbo.Users, for reads too. Each statement changes only the metadata,
    so the lock is short, whatever the size of the table.
*/

-- "with nocheck": new rows are checked, the existing ones are not read. With "with check" nobody can read or write
-- the table until all of its rows are checked, and "check constraint" later locks it in the same way.
-- That every name was copied is checked before the release, by the tests of 008.migration.sql.
-- On a small table use "with check": SQL Server does not trust this constraint (sys.check_constraints.is_not_trusted).
-- Not in 008.migration.sql: a row of the old application has no FullName until the trigger fills it, after the check.
alter table dbo.Users with nocheck
add constraint CK_Users_FullName_NotNull check ( FullName is not null )
go

drop trigger dbo.TMP_Users_SyncFullName
go

-- UX_Users_FullName keeps its filter: without the filter the index has to be built again, from the whole table.
-- A search by the name uses it as it is. Only a foreign key cannot refer to it.
drop index IDX_Users_Name on dbo.Users
go

alter table dbo.Users
drop constraint TMP_DF_Users_Name, column Name
go
```

```sql
-- Migrations/008.setup.test.sql
/*
    The data of the tests of migration 008: 008.*.test.sql.
    Runs before the migration, on the tables as migrations 001-007 and their breaking scripts left them.
    Migration 002 inserts the admin with id 1, so the rows here have ids of their own.
*/
set identity_insert dbo.Users on;

-- Adding 5k users to test migration batches.
insert into dbo.Users ( UserId, Name )
select 1000 + s.Num, concat('User ', s.Num)
from ( select top(5000) row_number() over ( order by ( select null ) ) as Num
       from sys.all_columns -- sys.columns has only about 1000 rows in a new database
     ) s;

-- The users that the tests check by value. Their ids are the highest, so new users come right after them.
insert into dbo.Users ( UserId, Name )
values
      ( 10001, 'Eve Adams' )
    , ( 10002, 'Bob Baker' )
    , ( 10003, 'Carl Adams' )
    , ( 10004, 'Dina Davis' )
    -- ids of 0 and below: a copy that starts from id 1 leaves them out
    , ( 0, 'Hugo Fisher' )
    , ( -1, 'Iris Fisher' )
    , ( -2, 'Jack Fisher' );

set identity_insert dbo.Users off;
```

```sql
-- Migrations/008.names-are-copied.test.sql
-- The copy goes through all users: all of its batches, also those with an id of 0 or below.

---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- the users of 008.setup.test.sql, and the admin of migration 002

---------------------------------------------------------
-- Act
---------------------------------------------------------
-- 008.migration.sql


---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
select UserId, Name, FullName
from dbo.Users
where Name not like 'User %';

-- the generated users: counted, not listed
select count(*) as Users, count(iif(FullName = Name, 1, null)) as Copied
from dbo.Users
where Name like 'User %';

select 'rows-unordered' as assert;

-- Expected
select UserId, Name, Name as FullName
from ( values
      ( -2, 'Jack Fisher' )
    , ( -1, 'Iris Fisher' )
    , ( 0, 'Hugo Fisher' )
    , ( 1, 'Admin' )
    , ( 10001, 'Eve Adams' )
    , ( 10002, 'Bob Baker' )
    , ( 10003, 'Carl Adams' )
    , ( 10004, 'Dina Davis' )
) v ( UserId, Name );

select 5000 as Users, 5000 as Copied;
```

```sql
-- Migrations/008.old-app-updates-are-synced.test.sql
/*
    The previous version of the application still runs after the migration. It knows only the old column: the sync trigger copies its changes
    to the new one. A test in Tests/ or Code/ cannot check it: it also runs after 008.breaking.sql, which drops the column.
    Here the names of existing users change. New users: 008.old-app-inserts-are-synced.test.sql
*/

---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- users 10001-10004: 008.setup.test.sql, their names are copied by 008.migration.sql


---------------------------------------------------------
-- Act
---------------------------------------------------------

update dbo.Users set Name = 'Eve Clark' where UserId = 10001; -- changed
update dbo.Users set Name = 'BOB BAKER' where UserId = 10002; -- only the case changes

-- two names swapped in one statement
update dbo.Users set Name = iif(UserId = 10003, 'Dina Davis', 'Carl Adams') where UserId in ( 10003, 10004 );


---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
-- The binary collation: the names are compared with their case
select UserId, Name collate Latin1_General_BIN2 as Name, FullName collate Latin1_General_BIN2 as FullName
from dbo.Users
where UserId > 10000;

select 'rows-unordered' as assert;

-- Expected
select UserId, Name, Name as FullName
from ( values
      ( 10001, 'Eve Clark' )  -- changed
    , ( 10002, 'BOB BAKER' )  -- changed
    , ( 10003, 'Dina Davis' ) -- swapped
    , ( 10004, 'Carl Adams' ) -- swapped
) v ( UserId, Name );
```

```sql
-- Migrations/008.new-app-inserts-are-synced.test.sql
/*
    The new application adds users. It knows only the new column, while the previous version of the application, still running or back
    after a rollback, reads the old one: the sync trigger copies the names back.
    The names of existing users: 008.new-app-updates-are-synced.test.sql
*/

---------------------------------------------------------
-- Act
---------------------------------------------------------

-- two new users in one statement: Name gets its temporary default, which has to be another one in every row because of IDX_Users_Name
declare @NewUsers table ( UserId int, FullName nvarchar(128) );

insert into dbo.Users ( FullName )
output inserted.UserId, inserted.FullName into @NewUsers
values ( 'Finn Evans' ), ( 'Gina Evans' );


---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
select UserId, Name, FullName
from dbo.Users
where UserId in ( select UserId from @NewUsers );

select 'rows-unordered' as assert;

-- Expected
select UserId, FullName as Name, FullName
from @NewUsers;
```

Two more tests, `008.old-app-inserts-are-synced.test.sql` and `008.new-app-updates-are-synced.test.sql`, are these with `Name` and `FullName` swapped.

What to keep when you change the example:
- **The trigger comes before the copy.** In the other order a name that the old application writes between the two is lost.
- **The setup has more rows than one batch.** With fewer the test of the copy passes for a loop that ends after its first batch. Take the loop out once: the test has to fail.
- **The trigger knows an insert of the old application** by `FullName is null` and no rows in `Deleted`. Without the condition on `Deleted` it takes an update to `null` for such an insert and writes the old name back, without an error.
- **The temporary default** must pass the check constraints of the old column. `newid()` needs 36 characters, a shorter column fails with Msg 8115: `left(convert(varchar(36), newid()), 20)` for `nvarchar(20)`. For a number take a sequence below the real values: `create sequence dbo.TMP_Users_Code as int start with -1 increment by -1;`, `default next value for dbo.TMP_Users_Code`, and drop it in the breaking script after the column.
- **Standard edition has no `online = on`** (Msg 1712): leave it out. The writes then wait for the build, 0.3 s on 2 million rows, because the column is still empty. After the copy it takes much longer.
- **A filtered index needs `QUOTED_IDENTIFIER ON`** in every session that writes the table, otherwise Msg 1934. `sqlcmd` has it off without `-I`, and a procedure keeps the setting it was created with: `select object_name(object_id) from sys.sql_modules where uses_quoted_identifier = 0`. Correct these in an earlier release.
- **Other indexes, check constraints and foreign keys** of the old column: create them on the new column too, the indexes before the copy with `online = on`, the constraints `with nocheck`. Drop the old ones in the breaking script before the column. For a unique constraint on `Name` it is `drop constraint UQ_Users_Name` instead of `drop index`.
- **A foreign key to `FullName`** cannot refer to a filtered index (Msg 1776). Begin the breaking script with the same index without its filter, `with ( drop_existing = on, online = on )`, and add the key after it, `with nocheck`. As the first statement: a later one builds the index while the locks of the earlier ones block the table.
- **Bulk loads do not fire triggers** by default (`bulk insert`, `bcp`, `SqlBulkCopy`): their rows have no `FullName`, and the breaking script drops the name without an error. Load with `fire_triggers` (`SqlBulkCopyOptions.FireTriggers`), or run the loop of the copy again before `Breaking`.

**Without a unique index, SQL Server**: leave out `UX_Users_FullName` in the migration and `drop index` in the breaking script. The default can be a constant, `N'?'`, which fits into a short column too.

**A nullable column, SQL Server** (verified on SQL Server 2017 and 2025): `Name nvarchar(128) null`, a row without a name is valid. The trigger is the same, with these changes around it:
- **No temporary default**, and no `drop constraint` for it in the breaking script: with it a row that the new application inserts without a name gets the default in both columns.
- **No check constraint** in the breaking script: with it a write without a name fails.
- **The copy has one more condition**, `and Name is not null`: without it every run updates the rows without a name again.
- **A unique index on `Name` needs a filter too**, otherwise an insert of two rows by the new application fails (Msg 2601). In the migration, before the trigger: `create unique index IDX_Users_Name on dbo.Users ( Name ) where Name is not null with ( drop_existing = on, online = on );`.
- **The tests of the updates clear a value too**, `set Name = null` and `set FullName = null`, and set one for a row that has none.

**A column that moves to another table, SQL Server** (verified on SQL Server 2017 and 2025): migration 007 of DemoMSSQL. `dbo.Person.PhoneNumber` becomes a row of `dbo.PersonPhones`. The steps are the same, but the sync needs a trigger on each table. Read the scripts before you write yours, `https://raw.githubusercontent.com/zacoders/DbLive/main/src/Demo/DemoMSSQL/Scripts/Migrations/<file>`: `007.migration.sql`, `007.breaking.sql`, and the tests `007.setup.test.sql`, `007.phones-moved.test.sql`, `007.execute-permission-is-enough.test.sql`, `007.other-columns-change-no-phone.test.sql` and four of the writes, named as those of 008. What to keep:
- **Both directions.** With the first trigger alone the old application does not see what the new one writes, neither side by side nor after a rollback.
- **Each trigger stops its own second call, with `@@procid`.** Not `trigger_nestlevel(object_id('<the other trigger>'))`: `object_id` is null for a user that has only `execute` on the procedures, so every write fails with Msg 217. As the owner it works, and tests run as the owner: write one that does `execute as user`.
- **The unique index**: one row of the new table for the old column. Without it the triggers write one value over the other. The new application switches the primary row in one `update`, or clears the old one first.
- **A unique index on the old column** needs a filter before the new application runs. It inserts the person first and the phone next, and a plain index allows one person without a phone (Msg 2601). In the migration, before the triggers: `create unique index UX_Person_PhoneNumber on dbo.Person ( PhoneNumber ) where PhoneNumber is not null with ( drop_existing = on, online = on );`. A unique index on the phone of the new table needs none: the trigger inserts whole rows.
- **`forceseek`**: without it SQL Server scans the new table in a part of the batches of the copy, and locks all of it.
- **The copy sets the old column**, `set PhoneNumber = PhoneNumber`: an `update` of another column copies nothing, without an error.
- **Both applications retry Msg 1205** while they run side by side. A write of the old application locks the old table, then the new one in the trigger; a write of the new application locks them in the other order. Two writes of the same person at the same moment deadlock (verified): rare, and the tables stay in sync. Repeat the whole transaction, not only the statement. The old application needs the retry before the migration is deployed. No hint in the triggers prevents it: an `after` trigger starts when its own table is already locked.
- **`OUTPUT` without `INTO`** (Msg 334) now fails on the new table too: the new application needs `HasTrigger` in its model for `dbo.PersonPhones`.
- **The breaking script drops both triggers** before the column, the one of the new table first. One that is left fails every write of the new table (Msg 207). In the other order the two and a write of the new application deadlock (Msg 1205). In this order it is rare, not impossible: the application retries Msg 1205, or `Breaking` runs at a quiet time.

**Example, PostgreSQL** (verified on PostgreSQL 13 and 19): migration 20261231120000 of Demo.PostgreSQL.Chinook. `employee.title`, a nullable `varchar(30)`, becomes `job_title`. For a `not null` column see below.

```json
// Migrations/20261231120000.employee-job-title.settings.json
{
  "TransactionWrapLevel": "None" // the migration commits by itself: after the trigger, and after each batch of the copy
}
```

```sql
-- Migrations/20261231120000.employee-job-title.sql
/*
    employee.title becomes job_title
    * new column employee.job_title
    * and a data migration trigger, which keeps both columns equal
    * data migration to the new column

    No step blocks employee for long, whatever its size: a step changes only the metadata, or locks one batch of rows.

    Runs without a transaction of DbLive (20261231120000.employee-job-title.settings.json) and commits by itself.
    One "do" block, alone in its file: PostgreSQL runs a file of several statements in one transaction, and "commit" fails there.
    After a failure the next deployment runs the whole script again, so each step can run twice.
*/
do $do$
declare
    batch_size int := 1000;
    from_id int; -- gets its value after the first commit, see below
    to_id int;
    row_count int;
begin
    -- without a default, so only the metadata changes
    alter table employee add column if not exists job_title varchar(30);

    -- Temporary: keeps both columns equal while the old and the new application run
    create or replace function tmp_employee_sync_job_title() returns trigger
    language plpgsql
    as
    $$
    begin
        if tg_op = 'INSERT' then
            if new.job_title is null then
                new.job_title := new.title; -- the old application, or an employee without a title
            else
                new.title := new.job_title; -- the new application
            end if;

        -- "is distinct from" and not "<>": an application can clear the title, or set it for an employee who has none
        elsif new.job_title is distinct from old.job_title then
            new.title := new.job_title; -- the new application
        elsif new.title is distinct from old.title then
            new.job_title := new.title; -- the old application
        end if;

        return new;
    end;
    $$;

    -- not "create or replace trigger": PostgreSQL 13 does not have it
    drop trigger if exists tmp_employee_sync_job_title on employee;

    create trigger tmp_employee_sync_job_title
    before insert or update on employee
    for each row execute function tmp_employee_sync_job_title();

    -- The column and its trigger appear together, and the lock of "alter table" ends here, before the copy.
    commit;

    -- Initial data migration: copies the existing titles, 1000 employees per batch.
    -- Starts from the smallest id, not from 0: ids can be 0 or negative.
    -- Not in "declare": it runs before "alter table" has waited for the open transactions, and one of them can add a smaller id.
    from_id := (select min(employee_id) from employee);

    loop
        -- the last employee of the batch
        select max(employee_id), count(*) into to_id, row_count
        from (
            select employee_id
            from employee
            where employee_id >= from_id
            order by employee_id
            limit batch_size
        ) b;

        update employee
        set job_title = title
        where employee_id between from_id and to_id
          and job_title is null -- the other rows are copied already, by the trigger or by an earlier run of the script
          and title is not null; -- nothing to copy

        commit; -- each batch locks only its rows, and only until here

        exit when row_count < batch_size;

        -- this employee is done, the next batch only starts from it
        from_id := to_id;
    end loop;
end
$do$;
```

```sql
-- Migrations/20261231120000.breaking.sql
/*
    Breaking Migration:
        * Dropping the temporary data migration trigger and its function
        * Removing title column from employee table

    Runs in one transaction and locks employee, for reads too. Each statement changes only the metadata,
    so the lock is short, whatever the size of the table.

    No "set not null" for job_title: an employee without a title is valid.
    That every title was copied is checked before the release, by the tests of 20261231120000.employee-job-title.sql.
*/
drop trigger tmp_employee_sync_job_title on employee;

drop function tmp_employee_sync_job_title();

alter table employee drop column title;
```

```sql
-- Migrations/20261231120000.setup.test.sql
/*
    The data of the tests of migration 20261231120000: 20261231120000.*.test.sql.
    Runs before the migration, on the tables as the earlier migrations and their breaking scripts left them.
    The sample data has the employees 1-8, so the rows here have ids of their own, and the tests select only them.
*/

-- Adding 5k employees to test migration batches.
insert into employee (employee_id, last_name, first_name, title)
select 1000 + n, 'Generated', 'Employee', 'Title ' || n
from generate_series(1, 5000) n;

-- The employees that the tests check by value.
insert into employee (employee_id, last_name, first_name, title)
values
    (10001, 'Adams', 'Eve', 'Accountant'),
    (10002, 'Baker', 'Bob', 'Buyer'),
    (10003, 'Adams', 'Carl', 'Clerk'),
    (10004, 'Davis', 'Dina', 'Designer'),
    (10005, 'Evans', 'Finn', 'Engineer'),
    (10006, 'Evans', 'Gina', null), -- an employee without a title
    -- ids of 0 and below: a copy that starts from id 1 leaves them out
    (0, 'Fisher', 'Hugo', 'Planner'),
    (-1, 'Fisher', 'Iris', 'Recruiter'),
    (-2, 'Fisher', 'Jack', 'Trainer');
```

The five tests are as on SQL Server: `https://raw.githubusercontent.com/zacoders/DbLive/main/src/Demo/Demo.PostgreSQL.Chinook/Scripts/Migrations/20261231120000.<name>.test.sql`, where `<name>` is `titles-are-copied`, `old-app-updates-are-synced` and so on.

What differs from SQL Server:
- **A `before` trigger sets both columns of the row**, before `not null` and the unique indexes are checked, so the old column needs no temporary default and an index no filter. Statements with `returning` work on a table with a trigger.
- **The trigger compares the values.** When equality of the column ignores case, a change of case only is lost: compare `new.job_title::text` for `citext`, `new.job_title collate "C"` for a nondeterministic collation, in both comparisons.
- **An index on the new column of a large table** has a version of its own after this one, `create unique index concurrently if not exists ...` alone in its file (Section 18.7): it cannot run in a `do` block. The breaking script stays with the migration of the copy.
- **A `not null` column**: `set not null` alone reads the whole table under an exclusive lock, but not when a valid check constraint says the same. Add to the end of the `do` block, after the loop:

```sql
    -- After the copy: before it, an update of a row that is not copied yet fails.
    alter table employee drop constraint if exists ck_employee_job_title_not_null;
    alter table employee add constraint ck_employee_job_title_not_null check (job_title is not null) not valid;
    commit; -- releases the lock of "add constraint"

    -- reads the table while the applications read and write it. Fails when the copy left a row out
    alter table employee validate constraint ck_employee_job_title_not_null;
```

and to the beginning of the breaking script:

```sql
alter table employee alter column job_title set not null;
alter table employee drop constraint ck_employee_job_title_not_null;
```
