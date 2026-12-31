# Zero-Downtime Deployment (24/7)

This is the practical runbook for shipping database changes to an **always-on** system with DbLive - no maintenance window, no dropped requests. The application keeps serving traffic while the database moves ahead of it.

It all works because of **one rule**: every migration and every code deploy is **backward-compatible**, and anything destructive is deferred to an explicit **breaking** phase that runs only after the old application is gone.

For the reasoning behind this model (the database as a service, the versioned procedure interface, expand/contract), see [Database as a Service](../database-as-service.md). This page focuses on *how* to do it.

## The golden rule

> Never break a running caller. Add the new; remove the old later.

- The database is a **service** with a **versioned SQL interface** (procedures, functions, views). Applications call named, versioned objects rather than internal tables.
- **Migrations only expand** internal state (add tables, columns, indexes, sync triggers). They never remove or rename what a running app still depends on.
- **Breaking contracts** the schema (drop legacy procedures, columns, triggers) and runs **last**, once no old app instances remain.

Every deploy runs in a fixed order: **migrations, then code, then (optionally) breaking**. You run the non-breaking part (migrations + code) **before** the application rollout, and the breaking part **after** the old application is drained. See [What a deployment does](index.md#what-a-deployment-does) for the full step list.

## The recipe

Follow these six steps for any change you want to ship without downtime.

### Step 1 - Write a backward-compatible migration

Migrations may only **expand**. Add tables, columns (nullable or with a default), and indexes. When reshaping storage, add the new structure alongside the old, keep them in sync with temporary triggers, and copy the existing rows. Do **not** drop or rename anything a running application still reads.

!!! warning "A `not null` column with a default on a large table"
    It can write every row, and every query of the table waits until that is done: seconds for a few million rows. On SQL Server Standard edition any default does it, on Enterprise and Developer only a default with a value per row, such as `newid()`. On PostgreSQL it is a volatile default, such as `gen_random_uuid()`, and `bigserial`; a constant or `now()` writes no rows.

    There add a nullable column with a default for new rows only:

    ```sql
    -- SQL Server, without "with values"
    alter table dbo.Orders add Source int null constraint DF_Orders_Source default 0;

    -- PostgreSQL, in two statements
    alter table orders add column token uuid;
    alter table orders alter column token set default gen_random_uuid();
    ```

    The existing rows keep `null`. Handle it in the procedures, or fill the rows in batches in a later version, see [Long-running migrations](migrations.md#long-running-migrations). Do not make the column `not null` afterwards: that reads the whole table under a lock.

The example moves phone numbers from `dbo.Person.PhoneNumber` to a new table `dbo.PersonPhones`. It is migration 007 of DemoMSSQL ([007.migration.sql](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Migrations/007.migration.sql)): it creates the table and the triggers, and then copies the existing rows.

In one transaction the migration would lock `dbo.Person`, for reads too, from `create trigger` until the whole copy is committed. So it runs without a transaction:

```json
// Migrations/007.migration.settings.json
{
  "TransactionWrapLevel": "None"
}
```

```sql
-- Migrations/007.migration.sql
-- Expand: add the new table, keep the legacy column in place for now
if object_id('dbo.PersonPhones') is null

    create table dbo.PersonPhones
    (
        PersonPhoneId int identity not null
      , PersonId int not null
      , PhoneNumber varchar(32) not null
      , IsPrimary bit not null constraint DEF_PersonPhones_IsPrimary default 0
      , CreatedUtc datetime2(2) not null
      , ModifiedUtc datetime2(2) not null
      , constraint PK_PersonPhones primary key clustered ( PersonPhoneId )

      -- The old application deletes a person and does not know this table. Without the key the phones stay for good,
      -- without the cascade the delete fails (Msg 547).
      , constraint FK_PersonPhones_Person
            foreign key ( PersonId )
            references dbo.Person ( PersonId )
            on delete cascade
    )
go

-- The new application finds the phones of a person by PersonId
if not exists ( select *
                from sys.indexes
                where object_id = object_id('dbo.PersonPhones')
                  and name = 'IX_PersonPhones_PersonId' )

    create index IX_PersonPhones_PersonId
    on dbo.PersonPhones ( PersonId )
go

-- One primary phone per person: dbo.Person.PhoneNumber has room for one.
-- To switch it, update both rows in one statement, or clear the old one first.
if not exists ( select *
                from sys.indexes
                where object_id = object_id('dbo.PersonPhones')
                  and name = 'UX_PersonPhones_Primary' )

    create unique index UX_PersonPhones_Primary
    on dbo.PersonPhones ( PersonId )
    where IsPrimary = 1
go

-- Temporary: what the old application writes goes to the new table
create or alter trigger dbo.TMP_DataMigration_Person_To_PersonPhones
on dbo.Person
after insert, update
as
    set nocount on;

    -- the two triggers fire each other: stop at the second call
    if trigger_nestlevel(@@procid) > 1 return;

    -- an update of another column does not touch the phones
    if not update(PhoneNumber) return;

    -- only the primary phone is synced: Person.PhoneNumber knows nothing about
    -- other phones, they are added by the new application and must not be touched.
    with cteSource
    as (
        select *
        from Inserted
        where PhoneNumber is not null
    ),
    cteTarget
    as (
        -- forceseek: without it SQL Server scans the table in a part of the batches below, and locks all of it
        select pp.*
        from dbo.PersonPhones pp with ( forceseek )
        where pp.IsPrimary = 1
          and pp.PersonId in ( select PersonId from Inserted )
    )
    merge into cteTarget as t
    using cteSource s on s.PersonId = t.PersonId
    when matched then
        update set
            PhoneNumber = s.PhoneNumber
          , ModifiedUtc = sysutcdatetime()
    when not matched then
        insert ( PersonId, PhoneNumber, IsPrimary, CreatedUtc, ModifiedUtc )
        values ( s.PersonId, s.PhoneNumber, 1, sysutcdatetime(), sysutcdatetime() )
    when not matched by source then
        -- the phone number was removed from dbo.Person
        delete;
go

-- Temporary: what the new application writes goes back to the old column.
-- The old application reads it, also after a rollback of the new one.
create or alter trigger dbo.TMP_DataMigration_PersonPhones_To_Person
on dbo.PersonPhones
after insert, update, delete
as
    set nocount on;

    -- the two triggers fire each other: stop at the second call
    if trigger_nestlevel(@@procid) > 1 return;

    -- PhoneNumber gets null when the person has no primary phone any more
    update p
    set PhoneNumber = pp.PhoneNumber
    from dbo.Person p
        left join dbo.PersonPhones pp on pp.PersonId = p.PersonId and pp.IsPrimary = 1
    where p.PersonId in
    (
        select PersonId from Inserted where IsPrimary = 1
        union
        select PersonId from Deleted where IsPrimary = 1
    );
go

-- Initial data migration: copies the existing phones, 1000 persons per batch.
-- No transaction: each batch commits on its own and locks only its rows of dbo.Person.
-- Starts from the smallest id, not from 0: ids can be 0 or negative.
declare @FromId int = ( select min(PersonId) from dbo.Person )
      , @ToId int
      , @RowCount int
      , @BatchSize int = 1000; -- keep it small, so that the locks do not escalate to the whole table

while 1 = 1
begin
    -- the last person of the batch
    select @ToId = max(PersonId), @RowCount = count(*)
    from ( select top ( @BatchSize ) PersonId
           from dbo.Person
           where PersonId >= @FromId
           order by PersonId
         ) b;

    -- A no-op update: it changes no data, but fires the trigger of dbo.Person,
    -- which copies the phones of the batch to dbo.PersonPhones.
    -- It has to set PhoneNumber, the trigger ignores an update of other columns.
    update dbo.Person
    set PhoneNumber = PhoneNumber
    where PersonId >= @FromId
      and PersonId <= @ToId;

    if @RowCount < @BatchSize break;

    -- this person is done, the next batch only starts from it
    set @FromId = @ToId;
end
go
```

What to keep when you change the example:

- **Every step can run twice.** Without a transaction a failure leaves the first steps in the database, and the next deployment runs the whole script again. So the table and the indexes are created only if they do not exist, the triggers with `create or alter`, and the no-op update of the copy is safe to repeat.
- **The triggers come before the copy.** In the other order a phone that the old application writes between the two is lost.
- **The copy runs in small batches.** One `update` of the whole table would lock it until the last row is copied. Each batch commits on its own.
- **A trigger in each direction.** The old application does not see what the new one writes without the second trigger, neither while both run nor after a rollback of the new one.
- **The foreign key with `on delete cascade`.** The old application deletes a person and does not know the new table. Without the key the phones of that person stay for good, without an error, and they are personal data. With a key without the cascade the delete fails with Msg 547: the migration breaks the running application. The key stays after the breaking phase. A phone that the new application adds for a person who was just deleted fails with Msg 547 too.
- **`update(PhoneNumber)`.** Without it every update of a person, of the name too, writes the phone again: more locks, and more deadlocks with the new application.
- **`trigger_nestlevel(@@procid)`.** Do not look for the other trigger by its name: `object_id()` of a trigger is `null` for an application that may only execute procedures. The check is then skipped, and every write of a phone fails with Msg 217, but not when you test it as the owner of the database.
- **The unique index.** With two primary phones of one person the triggers write one number over the other. The index makes the insert of the second one fail.
- **A retry of Msg 1205 in both applications** while they run side by side. The old application locks `dbo.Person` and then, in the trigger, `dbo.PersonPhones`; the new one locks them in the other order. When both write the phone of the same person at the same moment, SQL Server rolls one of them back as the victim of a deadlock. It is rare, and the two tables stay in sync. Repeat the whole transaction, not only the failed statement. The old application needs the retry before this migration is deployed. The triggers cannot prevent the deadlock: when an `after` trigger starts, its own table is already locked.
- **A unique index on the old column**, if yours has one, needs a filter. The new application inserts the person first and the phone next, and a unique index of SQL Server allows only one person without a phone. Recreate it in this migration, before the triggers: `create unique index UX_Person_PhoneNumber on dbo.Person ( PhoneNumber ) where PhoneNumber is not null with ( drop_existing = on, online = on )`. Without `online = on` every read and write of `dbo.Person` waits until the index is built, and that grows with the table. The option needs Enterprise or Developer edition or Azure SQL. Standard edition fails with Msg 1712: leave it out there, and run the migration of a large table at a quiet time.

!!! warning "SQL Server: `OUTPUT` without `INTO`"
    A statement with `OUTPUT` and without `INTO` fails on a table with an enabled trigger (Msg 334). So the migration that creates the sync trigger breaks a running application, or a procedure, that has such a statement for that table. Remove these statements in an earlier release. EF Core 7 and later writes them by default: declare the trigger in the model of that earlier release, `modelBuilder.Entity<Person>().ToTable(t => t.HasTrigger("TMP_DataMigration_Person_To_PersonPhones"))`.

    The new table has a trigger too, until the breaking phase. So the same goes for the statements of the new application for `dbo.PersonPhones`, and its model declares `TMP_DataMigration_PersonPhones_To_Person`.

The test database is new, so the copy runs on an empty table there and passes, whatever it leaves out. Test the copy and the triggers on prepared rows with [migration tests](../unit-testing/migration-tests.md), as DemoMSSQL does: after the breaking phase the new table has the only copy of the phones. Put more persons into the [setup](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Migrations/007.setup.test.sql) than one batch has, also without a phone and with ids of 0 and below. Then take the loop out of the migration once: the test of the copy has to fail.

Keep the copy in the migration that creates the triggers. The setup of its test then runs before the triggers exist, so only the copy can fill the new table.

Any other index on a large, live table needs a migration without a transaction too, one of its own - see [Transactions](#transactions) below.

### Step 2 - Add a new procedure version, do not mutate the old one

The interface is versioned. When the **contract** changes, **add a new version** (`GetUsers_v2`) instead of editing the version old apps still call (`GetUsers_v1`). Keep one file per logical object and change it in place; git history is your change log. When only the implementation changes and the contract stays the same, keep the name.

```sql
-- Earlier commit: GetUsers_v1 (still called by old apps)
create or alter proc dbo.GetUsers_v1
as
    select UserId, Name from dbo.Users where Deleted = 0
go
```

```sql
-- This commit: same file, new version for the new app
create or alter proc dbo.GetUsers_v2
as
    select UserId, Name from dbo.Users where Deleted = 0 and Active = 1
go
```

DbLive re-deploys code files but does **not** drop objects that are no longer mentioned. `GetUsers_v1` stays in the database until the breaking phase, so old callers keep working.

### Step 3 - Deploy the database (non-breaking)

Deploy migrations + code with the `Default` preset. Breaking is off, so nothing destructive runs.

```csharp
var deployer = new DbLiveBuilder()
    .LogToConsole()
    .SqlServer()
    .SetDbConnection(dbCnnString)
    .SetProject(Assembly.GetExecutingAssembly())
    .CreateDeployer();

// Migrations + Code, no breaking. Run this BEFORE the app rollout.
await deployer.DeployAsync(DeployParameters.Default);
```

After this step the database serves **both** `GetUsers_v1` and `GetUsers_v2`. The old application is still fully functional.

### Step 4 - Roll out the new application

Deploy the new application version, which calls `GetUsers_v2`. Use a rolling or blue-green rollout so old and new instances run **in parallel** - both are valid against the current database.

### Step 5 - Drain the old application

Shift all traffic to the new version and wait for old instances to finish in-flight work, then remove them. Do not proceed until **no** instance calls the legacy interface (`_v1`) anymore.

If the new version misbehaves up to this point, roll back the application and leave the database as it is: it still serves the old version. Do not run step 6 for a release whose application was rolled back. See [Roll back a release](migrations.md#roll-back-a-release).

### Step 6 - Run the breaking phase

Only now, with no old callers left and the release confirmed, run the `Breaking` preset to contract the schema: drop superseded procedures, remove legacy columns, and delete temporary sync triggers. It is the point of no return: after it, fix forward.

```csharp
// Old app is gone. Safe to drop legacy objects and columns.
await deployer.DeployAsync(DeployParameters.Breaking);
```

```sql
-- Code/dbo/GetUsers.breaking.sql, next to GetUsers.sql
drop proc if exists dbo.GetUsers_v1
```

```sql
-- Migrations/007.breaking.sql
-- Both triggers: one that is left fails every write of a phone once the column is gone
-- The trigger of the new table first: a write of the new application locks dbo.PersonPhones and then, in this
-- trigger, dbo.Person. Dropped in the other order, the two can deadlock, and the application gets Msg 1205.
drop trigger if exists dbo.TMP_DataMigration_PersonPhones_To_Person
go

drop trigger if exists dbo.TMP_DataMigration_Person_To_PersonPhones
go

alter table dbo.Person drop column if exists PhoneNumber
go
```

Even in this order a write of the application is, rarely, the victim of a deadlock with `drop trigger`: let the application retry Msg 1205, or run the breaking phase at a quiet time.

The old procedure version is dropped by a breaking script of the Code folder, next to its file; legacy columns and sync triggers by the breaking script of the migration (`007.breaking.sql` in the example). When a later migration still reads the column, they belong to the breaking script of that one: see [With and without the earlier breaking scripts](breaking-changes.md#with-and-without-the-earlier-breaking-scripts). Code breaking scripts run on every breaking deployment, so write them with `if exists`. See [Dropping an old procedure version](breaking-changes.md#dropping-an-old-procedure-version).

The breaking deployment fails with `CodeNotDeployedException` if the code of this build is not deployed yet (step 3 failed or was skipped), so a breaking stage started too early cannot drop `GetUsers_v1` under the running old application.

Both presets are described in [Deployment](index.md#presets). A deployment does not run the SQL tests; run them in CI against a disposable database ([SQL tests](index.md#sql-tests)).

## Transactions

DbLive does **not** wrap the whole deployment in a single transaction: each migration commits or rolls back on its own, and the system stays operational between migrations. A script that builds an index online or moves data in a busy table can run without a transaction (`"TransactionWrapLevel": "None"` in its item settings file); write it to be re-runnable, because after a failure the next deployment runs it again from the start. The first index of a view is the exception on SQL Server: it cannot be built online and [needs downtime](code.md#indexed-views). See [Choosing a transaction level](../project/configuration.md#choosing-a-transaction-level) and [Item settings](../project/configuration.md#item-settings).

## Worked example

Moving phone numbers out of `Person` into a dedicated `PersonPhones` table is a complete zero-downtime change; DemoMSSQL migration 007 implements it. See [Table Split Example](../examples/table-split.md).

## Pre-flight checklist

Before you deploy, confirm each of these - DbLive provides the rails, but backward-compatibility discipline is a team responsibility:

- [ ] The migration only **expands** (no dropped or renamed columns/tables that a running app uses).
- [ ] Reshaped storage has **sync triggers** in both directions, keeping old and new in step during the transition.
- [ ] A migration that moves or changes rows has a [migration test](../unit-testing/migration-tests.md): in every other test it runs on empty tables.
- [ ] Interface contract changes add a **new procedure version** rather than mutating the old one; implementation-only changes keep the name.
- [ ] Procedures stay **thin** - data access and atomic DB operations, not application business logic.
- [ ] The new application references the **correct version** (`_v2`, not `_v1`) and never queries internal tables directly.
- [ ] Old application instances are **fully drained** before the breaking deploy.
- [ ] The breaking script drops **every** superseded object, column, and temporary trigger.

## CI/CD mapping

A release pipeline separates the safe deploy from the breaking deploy:

```mermaid
sequenceDiagram
    participant CI
    participant DbLive
    participant DB
    participant App
    CI->>DbLive: DeployAsync Default
    DbLive->>DB: Migrations + Code
    CI->>App: Deploy new version
    Note over App,DB: Old and New apps online
    Note over App,DB: Switch users to the new app
    CI->>App: Drop Old App Version
    CI->>DbLive: DeployAsync Breaking
    DbLive->>DB: breaking scripts
```

Run **Default** as part of (or just before) the application release. Gate **Breaking** behind a separate step that runs only once the old application has been decommissioned.

## Next steps

- [Database as a Service](../database-as-service.md) - the why behind zero-downtime and the versioned interface
- [Getting Started](../gettingstarted.md) - set up a project and run your first deploy
- [Table Split Example](../examples/table-split.md) - expand/contract in practice
- [Project Configuration](../project/configuration.md) - `TransactionWrapLevel` and other settings
- [DemoMSSQL](https://github.com/zacoders/DbLive/tree/main/src/Demo/DemoMSSQL) - migrations, code, breaking, and tests
