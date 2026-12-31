# DbLive: rename or move a column without downtime

> One file of the DbLive reference for AI agents. Read https://zacoders.github.io/DbLive/llms.txt first: it has the hard rules ("rule 14") and says when to open which file.
> Sections by file, `https://zacoders.github.io/DbLive/llms/<file>`: `code.md` 6, 7, 18.6; `csharp-api.md` 11.1, 11.2, 11.3, 11.4, 11.5; `database.md` 15, 16; `deployment.md` 10, 12, 18.8; `docker-image.md` 19; `exceptions.md` 17.1; `files-and-settings.md` 4, 9; `migrations.md` 5, 8.6, 18.3, 18.4, 18.7, 18.9; `project.md` 2, 3, 14, 18.1, 18.2, 18.10, 18.11; `rename-column.md` 18.5; `running-tests.md` 8.2; `test-failures.md` 17.2; `test-frameworks.md` 11.6, 13, 18.12; `writing-tests.md` 8.1, 8.3, 8.4, 8.5.

### 18.5 Rename or move a column (expand/contract)
1. Migrations. Version v adds the new column or table and a temporary trigger that keeps old and new in sync. Version v+1 copies the existing rows, in batches (Section 18.7); the copy can be at the end of version v for a small table, or when version v runs without a transaction and each of its steps can run twice (`src/Demo/DemoMSSQL/Scripts/Migrations/007.migration.sql` of the DbLive repository). Next to the copy a migration test of it and one of the trigger, `<version>.setup.test.sql` and `<version>.<name>.test.sql` (Section 8.6): on the empty tables of a test database a wrong copy passes, and step 3 drops the only copy of what it left out.
2. Code: new procedure versions (`..._v2`) use the new structure; old versions keep working (Section 18.6).
3. Breaking script of the version that copies the rows, `<v+1>.breaking.sql`: drop the sync trigger and the old column. Drop the old procedure versions in breaking scripts next to their files (Section 6.1); they run before the migration breaking scripts, so a view or function of the old version that reads the old column is gone before the column is dropped.
4. Release: deploy `Default` → deploy the new app → drain the old app → deploy `Breaking`. Until `Breaking` runs, the previous application works on the new schema, so a rollback is a rollback of the application (Section 18.8). Run `Breaking` only when the release is confirmed.

**Before the release, SQL Server:** a statement with `OUTPUT` and without `INTO` fails on a table with an enabled trigger (Msg 334), so the migration that creates the sync trigger breaks an application that runs such statements. Remove them in an earlier release, from the procedures too. EF Core 7 and later writes them by default: declare the trigger in the model of that earlier release, `modelBuilder.Entity<User>().ToTable(t => t.HasTrigger("TMP_Users_SyncFullName"))`.

**Example, SQL Server** (verified on SQL Server 2017 and 2025): `dbo.Users.Name` becomes `FullName`. `Name` is `not null`; for a nullable column see the changes below. The table before:

```sql
create table dbo.Users
(
    UserId int not null identity(1, 1),
    Name nvarchar(100) not null,
    constraint PK_Users primary key ( UserId )
);
```

```
Migrations/
  002.add-full-name.sql                      the column and the sync trigger
  003.copy-full-name.sql                     the copy of the rows, in batches
  003.copy-full-name.settings.json
  003.breaking.sql                           drops the trigger and Name
  003.setup.test.sql                         the data of both tests
  003.names-are-copied.test.sql
  003.old-and-new-app-are-synced.test.sql
```

```sql
-- Migrations/002.add-full-name.sql
-- Expand: FullName next to Name. Runs in one transaction, so no write gets between the new column and its trigger.
alter table dbo.Users add
    FullName nvarchar(100) null
    -- the new application inserts rows without Name, which is not null. The trigger replaces the value.
  , constraint TMP_DF_Users_Name default N'?' for Name;
go

-- Temporary: keeps both columns equal while the old and the new application run
create trigger dbo.TMP_Users_SyncFullName
on dbo.Users
after insert, update
as
    set nocount on;

    -- the updates below fire the trigger again in a database with RECURSIVE_TRIGGERS on
    if trigger_nestlevel(@@procid) > 1 return;

    if update(FullName) -- true for every insert, also of the old application
    begin
        -- the new application wrote FullName. In an update also null: it cleared the value
        update u
        set Name = i.FullName
        from dbo.Users u
            join inserted i on i.UserId = u.UserId
        where i.FullName is not null
           or exists ( select * from deleted );

        -- the old application inserted a row without FullName
        update u
        set FullName = i.Name
        from dbo.Users u
            join inserted i on i.UserId = u.UserId
        where i.FullName is null
          and not exists ( select * from deleted );
    end
    else if update(Name) -- the old application changed Name
    begin
        update u
        set FullName = i.Name
        from dbo.Users u
            join inserted i on i.UserId = u.UserId;
    end
go
```

```json
// Migrations/003.copy-full-name.settings.json
{ "TransactionWrapLevel": "None", "Timeout": "01:00:00" }
```

```sql
-- Migrations/003.copy-full-name.sql
-- Copies the rows written before migration 2, 1000 per batch. Each batch commits on its own. Can run again after a failure.
declare @FromId int = ( select min(UserId) from dbo.Users )
      , @ToId int
      , @RowCount int
      , @BatchSize int = 1000; -- keep it small, so that the locks do not escalate to the whole table

while 1 = 1
begin
    -- the last user of the batch
    select @ToId = max(UserId), @RowCount = count(*)
    from ( select top ( @BatchSize ) UserId from dbo.Users where UserId >= @FromId order by UserId ) b;

    -- changes no value, but fires the sync trigger, which writes FullName
    update dbo.Users
    set Name = Name
    where UserId between @FromId and @ToId
      and FullName is null;

    if @RowCount < @BatchSize break;

    set @FromId = @ToId; -- this user is done, the next batch only starts from it
end
```

```sql
-- Migrations/003.setup.test.sql
-- Rows as they were before migration 2. With the trigger on, it would fill FullName here and leave nothing to copy.
disable trigger dbo.TMP_Users_SyncFullName on dbo.Users;
go
set identity_insert dbo.Users on;

-- also ids of 0 and below: a copy that starts from id 1 leaves them out
insert into dbo.Users ( UserId, Name )
values ( -1, N'Ann' ), ( 0, N'Bob' ), ( 1, N'Carl' ), ( 2, N'Dina' ), ( 3, N'Eve' );

-- more users than one batch of the copy. Not from sys.columns: it has only about 1000 rows in a new database
insert into dbo.Users ( UserId, Name )
select 1000 + Num, concat(N'User ', Num)
from ( select top ( 5000 ) row_number() over ( order by ( select null ) ) as Num from sys.all_columns ) s;

set identity_insert dbo.Users off;

-- the next new user gets the id 4, not 6001
dbcc checkident ( 'dbo.Users', reseed, 3 );
go
enable trigger dbo.TMP_Users_SyncFullName on dbo.Users;
```

```sql
-- Migrations/003.names-are-copied.test.sql
select UserId, FullName from dbo.Users where UserId <= 1000;

-- the generated users: counted, not listed
select count(*) as Users, count(iif(FullName = concat(N'User ', UserId - 1000), 1, null)) as Copied
from dbo.Users
where UserId > 1000;

select 'rows-unordered' as assert;

select UserId, FullName
from ( values ( -1, N'Ann' ), ( 0, N'Bob' ), ( 1, N'Carl' ), ( 2, N'Dina' ), ( 3, N'Eve' ) ) v ( UserId, FullName );

select 5000 as Users, 5000 as Copied;
```

```sql
-- Migrations/003.old-and-new-app-are-synced.test.sql
---------------------------------------------------------
-- Act
---------------------------------------------------------
-- the old application knows only Name. Two rows in one statement: with one row a wrong unique index on FullName passes
insert into dbo.Users ( Name ) values ( N'Old insert 1' ), ( N'Old insert 2' );
update dbo.Users set Name = N'Old update' where UserId = 1;
update dbo.Users set Name = N'DINA' where UserId = 2; -- only the case changes

-- the new application knows only FullName
insert into dbo.Users ( FullName ) values ( N'New insert 1' ), ( N'New insert 2' );
update dbo.Users set FullName = N'New update' where UserId = 3;

---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
select Name, FullName
from dbo.Users
where UserId between 1 and 1000;

select 'rows-unordered' as assert;

-- Expected
select Name, Name as FullName
from ( values
    ( N'Old insert 1' ), ( N'Old insert 2' ), ( N'Old update' ), ( N'DINA' ), ( N'New insert 1' ), ( N'New insert 2' ), ( N'New update' )
) v ( Name );
```

```sql
-- Migrations/003.breaking.sql
-- Contract, after the old application is gone.
-- First the check: it fails while a row has no FullName, and Name is still there.
alter table dbo.Users with check 
add constraint CK_Users_FullName_NotNull 
check ( FullName is not null );
go
drop trigger dbo.TMP_Users_SyncFullName;
go
alter table dbo.Users drop constraint TMP_DF_Users_Name, column Name;
```

What to keep when you change the example:
- **The breaking script belongs to the version of the copy**, `003.breaking.sql`. The tests of migration 3 run after the breaking scripts of the earlier versions, so with `002.breaking.sql` the trigger and `Name` are gone before the copy (Section 5.5).
- **The setup switches the trigger off.** Otherwise the trigger fills `FullName` in the setup, and the test passes without any copy.
- **The setup has more rows than one batch.** With fewer the test passes for a loop that ends after its first batch.
- **The copy sets the old column**, `set Name = Name`, and the trigger writes `FullName`. After `set FullName = Name` the trigger writes `Name` again: with an index on `Name`, unique or not, the copy and the updates of the running application deadlock, and the application gets Msg 1205.
- **`update(FullName)`, not a comparison of the values.** With a case-insensitive collation `'ann' <> 'Ann'` is false, and a change of case only is lost.
- **`update(FullName)` is true for every insert**, so the trigger knows an insert of the old application by `FullName is null` and no rows in `deleted`. Without that statement its rows have no `FullName`, and the breaking script fails. Without the condition on `deleted` the trigger takes an update to `null` for such an insert and writes the old `Name` back, without an error. With it the update fails while `Name` is `not null` (Msg 515), and clears both columns when it is nullable.
- **The temporary default** lets the new application insert rows without the old column, which stays `not null`. It must pass the check constraints of the old column. A column that has a default already needs no other, unless it has a unique index (below).
- **`check ( FullName is not null )` instead of `alter column ... not null`.** Both read the whole table under a lock, but the check is much faster: 0.3 s against 5.4 s on 2 million rows. The column stays nullable in the metadata. On a small table use `alter column`.
- **Check constraints, indexes and foreign keys** of the old column: create them on the new column too, indexes in a version of their own (Section 18.7), and drop the old ones in the breaking script before the column. Not a unique index: next.

**A unique index on the old column, SQL Server** (verified on SQL Server 2017 and 2025): `Name` has `UX_Users_Name`. The index of `FullName` is filtered until the breaking script. A plain one breaks the running application: the trigger is an `after` trigger, so SQL Server checks the index while `FullName` of the new rows is null, and a unique index allows one `NULL`. An insert of two rows fails (Msg 2601), and an insert of one row waits for every other transaction that inserted one. The files are the same, with these changes:

```sql
-- Migrations/002.add-full-name.sql: the new application inserts rows without Name, and not null and UX_Users_Name are checked
-- before the trigger replaces the value. So the default differs in every row
alter table dbo.Users add
    FullName nvarchar(100) null
  , constraint TMP_DF_Users_Name default newid() for Name;
go

-- Temporary filter: the breaking script removes it
create unique index UX_Users_FullName 
on dbo.Users ( FullName ) 
where FullName is not null;
go
-- then the trigger, as above
```

```sql
-- Migrations/003.breaking.sql
-- Every row has a FullName now: the same index without the filter. It fails when several rows have none, the check when one has none.
create unique index UX_Users_FullName 
on dbo.Users ( FullName ) 
with ( drop_existing = on );
go

alter table dbo.Users with check 
add constraint CK_Users_FullName_NotNull check ( FullName is not null );
go

drop trigger dbo.TMP_Users_SyncFullName;
go

drop index UX_Users_Name on dbo.Users;
alter table dbo.Users drop constraint TMP_DF_Users_Name, column Name;
```

- **A large table: `online = on`, or downtime.** The build of the plain index blocks reads and writes of the table until the breaking script commits: 1.2 s on 2 million rows. With `( drop_existing = on, online = on )` they wait 0.3 s, for the check; keep the index the first statement. Only Enterprise and Developer editions and Azure SQL have it. On Standard edition stop the application while `Breaking` runs.
- **The filtered index exists before the copy**, so the tests of migration 3 insert rows with it. In migration 2 it is built under the lock of `alter table`, 0.2 s on 2 million rows. When that is too long, give it a version of its own between the two, with `online = on` (Section 18.7).
- **The temporary default differs in every row**: with a constant an insert of two rows by the new application fails. `newid()` needs 36 characters, a shorter column fails with Msg 8115: `left(convert(varchar(36), newid()), 20)` for `nvarchar(20)`. For a number take a sequence below the real values: `create sequence dbo.TMP_Users_Code as int start with -1 increment by -1;`, `default next value for dbo.TMP_Users_Code`, and drop it in the breaking script after the column.
- **A filtered index needs `QUOTED_IDENTIFIER ON`** in every session that writes the table, otherwise Msg 1934. `sqlcmd` has it off without `-I`, and a procedure keeps the setting it was created with: `select object_name(object_id) from sys.sql_modules where uses_quoted_identifier = 0`. Correct these in an earlier release.
- **A foreign key to `FullName`** cannot refer to a filtered index (Msg 1776): add it in the breaking script, after the plain one.
- A unique constraint on `Name` is the same: `drop constraint UQ_Users_Name` instead of `drop index`.

**A nullable column, SQL Server** (verified on SQL Server 2017 and 2025): `Name nvarchar(100) null`, a row without a name is valid. The files and the trigger are the same, with these changes:
- **No temporary default.** `Name` needs none, and with `TMP_DF_Users_Name` a row that the new application inserts without a name gets `?` in both columns.
- **No check in the breaking script.** `CK_Users_FullName_NotNull` fails on a row without a name: leave it out. The test of the copy fails before the release when the copy leaves a row out, so the script does not read the table again:

```sql
-- Migrations/003.breaking.sql
drop trigger dbo.TMP_Users_SyncFullName;
go

alter table dbo.Users drop column Name;
```

- **The test of the sync clears the value too**, as each application does: `update dbo.Users set FullName = null where UserId = 0;` and `update dbo.Users set Name = null where UserId = -1;`, with `where UserId <= 1000` in the actual rows and two more expected rows, `( null ), ( null )`.
- **A unique index on `Name`**: both indexes have the filter `is not null`, and there is no `newid()` default either. A plain `UX_Users_Name` gets the filter in migration 2, before the trigger: `create unique index UX_Users_Name on dbo.Users ( Name ) where Name is not null with ( drop_existing = on );`. Without it an insert of two rows by the new application fails (Msg 2601). The breaking script drops `UX_Users_Name` before the column, and `UX_Users_FullName` keeps its filter: a plain one allows one row without a name.

**A column that moves to another table, SQL Server** (verified on SQL Server 2017 and 2025): `dbo.Person.PhoneNumber` becomes a row of `dbo.PersonPhones`. The versions, the tests and the breaking script are as above, and the sync needs a trigger on each table:

```sql
create table dbo.PersonPhones
(
    PersonPhoneId int not null identity(1, 1) constraint PK_PersonPhones primary key,
    PersonId int not null,
    PhoneNumber varchar(32) not null,
    IsPrimary bit not null
);

create unique index UX_PersonPhones_Primary on dbo.PersonPhones ( PersonId ) where IsPrimary = 1;
go

create trigger dbo.TMP_Person_To_PersonPhones on dbo.Person after insert, update
as
    set nocount on;
    if trigger_nestlevel(@@procid) > 1 return; -- the two triggers fire each other
    if not update(PhoneNumber) return;

    with s as ( select PersonId, PhoneNumber from inserted where PhoneNumber is not null ),
         t as ( select * from dbo.PersonPhones with ( forceseek ) where IsPrimary = 1 and PersonId in ( select PersonId from inserted ) )
    merge into t using s on s.PersonId = t.PersonId
    when matched then 
        update set PhoneNumber = s.PhoneNumber
    when not matched then 
        insert ( PersonId, PhoneNumber, IsPrimary ) 
        values ( s.PersonId, s.PhoneNumber, 1 )
    when not matched by source then delete; -- PhoneNumber is null now
go

create trigger dbo.TMP_PersonPhones_To_Person on dbo.PersonPhones after insert, update, delete
as
    set nocount on;
    if trigger_nestlevel(@@procid) > 1 return;

    update p
    set PhoneNumber = pp.PhoneNumber -- null when no primary phone is left
    from dbo.Person p
        left join dbo.PersonPhones pp on pp.PersonId = p.PersonId and pp.IsPrimary = 1
    where p.PersonId in ( 
        select PersonId from inserted where IsPrimary = 1 
        union 
        select PersonId from deleted where IsPrimary = 1 
    );
go
```

- **Both directions.** With the first trigger alone the old application does not see what the new one writes, neither side by side nor after a rollback.
- **Each trigger stops its own second call, with `@@procid`.** Not `trigger_nestlevel(object_id('<the other trigger>'))`: `object_id` is null for a user that has only `execute` on the procedures, so every write fails with Msg 217. As the owner it works, and tests run as the owner: write one that does `execute as user`.
- **The unique index**: one row of the new table for the old column. Without it the triggers write one value over the other. The new application switches the primary row in one `update`, or clears the old one first.
- **A unique index on the old column** needs a filter before the new application runs. It inserts the person first and the phone next, and a plain index allows one person without a phone (Msg 2601). In the migration of the triggers: `create unique index UX_Person_PhoneNumber on dbo.Person ( PhoneNumber ) where PhoneNumber is not null with ( drop_existing = on );`. A unique index on the phone of the new table needs none: the trigger inserts whole rows.
- **`forceseek`**: without it SQL Server scans the new table in a part of the batches of the copy, and locks all of it.
- **The copy sets the old column**, `set PhoneNumber = PhoneNumber`: an `update` of another column copies nothing, without an error.
- **Both applications retry Msg 1205** while they run side by side. A write of the old application locks the old table, then the new one in the trigger; a write of the new application locks them in the other order. Two writes of the same person at the same moment deadlock (verified): rare, and the tables stay in sync. Repeat the whole transaction, not only the statement. The old application needs the retry before the migration of the triggers is deployed. No hint in the triggers prevents it: an `after` trigger starts when its own table is already locked.
- **`OUTPUT` without `INTO`** (Msg 334) now fails on the new table too: the new application needs `HasTrigger` in its model for `dbo.PersonPhones`.
- **The breaking script drops both triggers** before the column. One that is left fails every write of the new table (Msg 207). The trigger of the new table first: a write of the new application locks the new table, then the old one, and with the triggers dropped in the other order the two deadlock (Msg 1205). In this order it is rare, not impossible: the application retries Msg 1205, or `Breaking` runs at a quiet time.

**Example, PostgreSQL** (verified on PostgreSQL 13 and 19): `users.name` becomes `full_name`, in the same files as on SQL Server. The table before:

```sql
create table users
(
    user_id int generated always as identity primary key,
    name varchar(100) not null
);
```

```sql
-- Migrations/002.add-full-name.sql
-- Expand: full_name next to name. Runs in one transaction, so no write gets between the new column and its trigger.
alter table users add column full_name varchar(100);

-- Temporary: keeps both columns equal while the old and the new application run
create function tmp_users_sync_full_name() returns trigger
language plpgsql
as $$
begin
    if tg_op = 'INSERT' then
        if new.full_name is null then
            new.full_name := new.name; -- the old application
        else
            new.name := new.full_name; -- the new application
        end if;
    elsif new.full_name is distinct from old.full_name then
        new.name := new.full_name;
    elsif new.name is distinct from old.name then
        new.full_name := new.name;
    end if;

    return new;
end $$;

create trigger tmp_users_sync_full_name
before insert or update on users
for each row execute function tmp_users_sync_full_name();
```

```json
// Migrations/003.copy-full-name.settings.json
{ "TransactionWrapLevel": "None", "Timeout": "01:00:00" }
```

```sql
-- Migrations/003.copy-full-name.sql
-- Copies the rows written before migration 2, 1000 per batch. Each batch commits on its own. Can run again after a failure.
do $$
declare
    batch_size int := 1000;
    from_id int := (select min(user_id) from users);
    to_id int;
    n int;
begin
    loop
        -- the last user of the batch
        select max(user_id), count(*) into to_id, n
        from (select user_id from users where user_id >= from_id order by user_id limit batch_size) b;

        update users
        set full_name = name
        where user_id between from_id and to_id
          and full_name is null;

        commit;

        exit when n < batch_size;
        from_id := to_id; -- this user is done, the next batch only starts from it
    end loop;
end $$;
```

```sql
-- Migrations/003.setup.test.sql
-- Rows as they were before migration 2. With the trigger on, it would fill full_name here and leave nothing to copy.
alter table users disable trigger tmp_users_sync_full_name;

-- also ids of 0 and below: a copy that starts from id 1 leaves them out
insert into users (user_id, name) overriding system value
values (-1, 'Ann'), (0, 'Bob'), (1, 'Carl'), (2, 'Dina'), (3, 'Eve');

-- more users than one batch of the copy
insert into users (user_id, name) overriding system value
select 1000 + n, 'User ' || n from generate_series(1, 5000) n;

-- the next new user gets the id 4: the identity does not see the ids above
alter table users alter column user_id restart with 4;

alter table users enable trigger tmp_users_sync_full_name;
```

```sql
-- Migrations/003.names-are-copied.test.sql
select user_id, full_name from users where user_id <= 1000;

-- the generated users: counted, not listed
select count(*) as users, count(*) filter (where full_name = 'User ' || (user_id - 1000)) as copied
from users
where user_id > 1000;

select 'rows-unordered' as assert;

select user_id, full_name
from (values (-1, 'Ann'), (0, 'Bob'), (1, 'Carl'), (2, 'Dina'), (3, 'Eve')) v (user_id, full_name);

select 5000 as users, 5000 as copied;
```

```sql
-- Migrations/003.old-and-new-app-are-synced.test.sql
---------------------------------------------------------
-- Act
---------------------------------------------------------
-- the old application knows only name
insert into users (name) values ('Old insert');
update users set name = 'Old update' where user_id = 1;
update users set name = 'DINA' where user_id = 2; -- only the case changes

-- the new application knows only full_name
insert into users (full_name) values ('New insert 1'), ('New insert 2');
update users set full_name = 'New update' where user_id = 3;

---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
select name, full_name
from users
where user_id between 1 and 1000;

select 'rows-unordered' as assert;

-- Expected
select name, name as full_name
from (values
    ('Old insert'), ('Old update'), ('DINA'), ('New insert 1'), ('New insert 2'), ('New update')
) v (name);
```

```sql
-- Migrations/003.breaking.sql
-- Contract, after the old application is gone. Runs in one transaction: when set not null fails
-- on a row without full_name, nothing is dropped.
alter table users alter column full_name set not null;

drop trigger tmp_users_sync_full_name on users;
drop function tmp_users_sync_full_name();

alter table users drop column name;
```

What to keep: the breaking script in the version of the copy, the setup with the trigger off, and the constraints and indexes of the old column, as on SQL Server. What differs:
- **A `before` trigger sets both columns of the row**, before the `not null` check, so `name` needs no temporary default. Statements with `returning` work on a table with a trigger.
- **A unique index on the new column is a plain one** from the start: the trigger fills the column before the index is checked, and the index allows many `NULL`.
- **The trigger compares the values.** When equality of the column ignores case, a change of case only is lost: compare `new.full_name::text` for `citext`, `new.full_name collate "C"` for a nondeterministic collation, in both comparisons.
- **A nullable column**: the trigger is the same, it tells an insert from an update by `tg_op`. `set not null` fails on a row without a name: leave it out of the breaking script. The two versions for a large table (below) are not needed then.
- **The copy is a `do` block alone in its file**, with `None` in its settings: otherwise its `commit` fails (Section 16).
- **`set not null` reads the whole table under an exclusive lock**, 0.1 s on 2 million rows. When that is too long, add two versions after the copy, one statement in each file, and put the breaking script into the last one, `005.breaking.sql`. In one file the two statements are one transaction, and `validate` reads the table under the exclusive lock of `add constraint`.

```sql
-- Migrations/004.check-full-name.sql
alter table users add constraint ck_users_full_name_not_null check (full_name is not null) not valid;
```

```sql
-- Migrations/005.validate-full-name.sql: reads the table, while the applications read and write it
alter table users validate constraint ck_users_full_name_not_null;
```

`005.breaking.sql` is `003.breaking.sql` with `alter table users drop constraint ck_users_full_name_not_null;` after `set not null`, which does not read the table again: 3 ms.
