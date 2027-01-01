# Table Split Example

**Scenario:** The `dbo.Person` table currently has a `PhoneNumber` column. Business requirements 
change to support multiple phone numbers per person, meaning the data must be moved to a new 
`dbo.PersonPhones` table.

Instead of a destructive migration that immediately breaks existing applications, DbLive recommends 
a transition in steps, without downtime:

1. **Internal State:** Two temporary triggers are introduced to synchronize data between the 
   legacy `dbo.Person.PhoneNumber` column and the new `dbo.PersonPhones` table in real-time:
   one on each table, so that each application sees what the other one writes.
   They sync only the primary phone: the legacy column knows nothing about the other phones, 
   which the new application adds, so the triggers must not touch them. A person has one 
   primary phone at most, and a unique index checks it.
   A foreign key with `on delete cascade` deletes the phones of a person that the old 
   application deletes. It is not temporary.
2. **Old Applications:** Continue using `GetPerson_v1`. The database still fulfills this 
   contract, allowing legacy apps to function without interruption.
3. **New Applications:** Upgrade to `GetPerson_v2` for core person data and use a new 
   `GetPersonPhones_v1` procedure to retrieve the list of multiple phone numbers.
4. **Breaking Phase (Cleanup):** Once all old applications are decommissioned, you can 
   safely run the breaking phase to clean up the legacy state, in this order:
   - The legacy `GetPerson_v1` procedure is dropped by a
     [breaking script of the Code folder](../deployment/breaking-changes.md#dropping-an-old-procedure-version)
     next to its file (`Code/dbo/GetPerson.breaking.sql`). These scripts run first, before
     the breaking scripts of migrations.
   - The breaking script of the migration (`007.breaking.sql`) removes the temporary triggers,
     as they are no longer needed, and drops the redundant `PhoneNumber` column from the
     `dbo.Person` table.

```mermaid
flowchart LR
    classDef class_Red   fill:#ffefdf,stroke:#c94a29
    classDef class_Green fill:#d4ffd4,stroke:#333,stroke-width:2px
    classDef class_Blue  fill:#e6f3ff,stroke:#336699,stroke-width:2px
    classDef class_White fill:#ffffff

    subgraph APPs [Applications]
        OldApp[Old Application]:::class_Red
        NewApp[New Application]:::class_Blue
    end

    subgraph DBService [Database]
        subgraph Interface [Stable Interface]
            GetPerson1["GetPerson_v1"]:::class_Red
            GetPerson2[GetPerson_v2]:::class_Blue
            GetPersonPhones[GetPersonPhones_v1]:::class_Blue
        end
        class Interface class_Green

        subgraph Internals [Internal Database State]
            PersonTable("dbo.Person table")
            Triggers[["Migration Triggers (Temporary)"]]
            PersonPhonesTable[/"dbo.PersonPhones table"/]
            PersonTable <--> Triggers
            Triggers <--> PersonPhonesTable
        end
        class Internals class_White

        GetPerson1 --> PersonTable
        GetPerson2 --> PersonTable
        GetPersonPhones --> PersonPhonesTable
    end

    OldApp --> GetPerson1
    NewApp --> GetPerson2
    NewApp --> GetPersonPhones
```

## Moving the existing data

The triggers keep new writes in sync; the rows that already exist still have to be copied. How to do it is up to the SQL developers; this is one example. DemoMSSQL copies them with an `update` of `PhoneNumber` that fires the trigger of `dbo.Person`. On a large, busy table a single statement in one transaction would lock the table for the whole copy. So the `update` runs in small batches, in a migration without a transaction (`"TransactionWrapLevel": "None"` in its [item settings file](../project/configuration.md#item-settings)), and each batch commits on its own. On PostgreSQL the whole migration is one `do` block, with a `commit` after the triggers and after each batch: a file with several statements runs as one implicit transaction ([example](../project/configuration.md#item-settings)). Such a script must be re-runnable: if it stops halfway, the next deployment runs it again from the start.

Test the move on prepared rows with a [migration test](../unit-testing/migration-tests.md). In all other tests the table is empty when the migration runs, so a copy that leaves rows out passes, and the breaking script then drops their only copy. Keep the copy in the migration that creates the triggers, as DemoMSSQL does: the setup of its test then runs before the triggers exist, so only the copy can fill the new table.

## In DemoMSSQL

The demo implements the storage side of this example (no `GetPerson` procedures):

| Step | Artifact | What happens |
|------|----------|--------------|
| Migration | [007.migration.sql](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Migrations/007.migration.sql) | New `PersonPhones` table and sync triggers; existing rows are copied in batches, without a transaction ([007.migration.settings.json](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Migrations/007.migration.settings.json)); the legacy `PhoneNumber` column stays |
| Migration tests | [007.phones-moved.test.sql](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Migrations/007.phones-moved.test.sql), [007.old-app-updates-are-synced.test.sql](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Migrations/007.old-app-updates-are-synced.test.sql), [007.old-app-inserts-are-synced.test.sql](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Migrations/007.old-app-inserts-are-synced.test.sql), [007.old-app-deletes-are-synced.test.sql](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Migrations/007.old-app-deletes-are-synced.test.sql) | On the rows of [007.setup.test.sql](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Migrations/007.setup.test.sql): every phone is copied, from every batch, and what the old application writes and deletes reaches the new table |
| | [007.new-app-updates-are-synced.test.sql](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Migrations/007.new-app-updates-are-synced.test.sql), [007.new-app-inserts-are-synced.test.sql](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Migrations/007.new-app-inserts-are-synced.test.sql), [007.execute-permission-is-enough.test.sql](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Migrations/007.execute-permission-is-enough.test.sql) | What the new application writes reaches the legacy column, also when it may only execute procedures |
| | [007.other-columns-change-no-phone.test.sql](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Migrations/007.other-columns-change-no-phone.test.sql) | An update of another column of `dbo.Person` does not touch the phones |
| Deploy (`Default`) | your pipeline | Old and new storage both work |
| App deploy | your pipeline | The new application version uses the new storage through the updated procedures |
| Breaking | [007.breaking.sql](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Migrations/007.breaking.sql) | Drop the sync triggers and the legacy `PhoneNumber` column |
| Rollback | your pipeline | Before the breaking phase, roll back the application: the database serves both versions, and the legacy column has the phones that the new version wrote. After it, fix forward ([Roll back a release](../deployment/migrations.md#roll-back-a-release)) |

See [Zero-Downtime Deployment](../deployment/zero-downtime.md) for the release steps.
