# Examples

## Walkthroughs

- [Table Split Example](table-split.md): moving a column into its own table without downtime, with versioned procedures and a temporary sync trigger.
- [Add a Stored Procedure and a Unit Test](../unit-testing/stored-proc-and-unit-test.md): the tutorial that continues Getting Started.

## Demo projects

The repository contains complete, tested projects under [`src/Demo`](https://github.com/zacoders/DbLive/tree/main/src/Demo). Use them as templates for structure, `settings.json` and test setup.

| Project | Engine | Shows |
|---------|--------|-------|
| [DemoMSSQL](https://github.com/zacoders/DbLive/tree/main/src/Demo/DemoMSSQL) | SQL Server | Migrations with breaking scripts, an item settings file for online indexes, code organised by schema with `CodeSubFoldersDeploymentOrder`, tests in `Code` and `Tests`, `setup.test.sql`, [migration tests](../unit-testing/migration-tests.md), BeforeDeploy/AfterDeploy, ProjectId |
| [DemoMSSQL.Tests](https://github.com/zacoders/DbLive/tree/main/src/Demo/DemoMSSQL.Tests) | SQL Server | `[SqlFact]` and `[SqlDeployFact]` on xUnit v3 with Testcontainers; a deployment to a local server |
| [DemoMSSQL.MSTest.Tests](https://github.com/zacoders/DbLive/tree/main/src/Demo/DemoMSSQL.MSTest.Tests) | SQL Server | The same SQL tests and the deployment test on MSTest, with the [recipe](../unit-testing/index.md#mstest) |
| [Demo.PostgreSQL.Chinook](https://github.com/zacoders/DbLive/tree/main/src/Demo/Demo.PostgreSQL.Chinook) | PostgreSQL | Timestamp versions with `EnforceTimestampVersion`, PL/pgSQL functions with tests, `rows-with-schema` assertions, a migration that fills missing values with its [test](../unit-testing/migration-tests.md) |
| [Demo.PostgreSQL.Chinook.Tests](https://github.com/zacoders/DbLive/tree/main/src/Demo/Demo.PostgreSQL.Chinook.Tests) | PostgreSQL | The same test setup for PostgreSQL |
| [AdventureWorks](https://github.com/zacoders/DbLive/tree/main/src/Demo/AdventureWorks) | SQL Server | A larger schema, from the AdventureWorks sample database of Microsoft, with [changes](https://github.com/zacoders/DbLive/blob/main/src/Demo/AdventureWorks/README.md) where the original is a bad example: views, triggers, functions and procedures with folder ordering; tests that an error in a procedure or a trigger reaches the caller; breaking scripts that drop retired procedures and a table; AfterDeploy scripts that set table and column descriptions and enable Query Store on every deployment |
| [DemoMSSQLEmpty](https://github.com/zacoders/DbLive/tree/main/src/Demo/DemoMSSQLEmpty) | SQL Server | A one-migration project, an older build of the database in tests: deploying it to a database deployed from DemoMSSQL fails with `DatabaseAheadOfProjectException` and changes nothing |

### Worth a look in DemoMSSQL

- [`007.migration.sql`](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Migrations/007.migration.sql), [`007.breaking.sql`](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Migrations/007.breaking.sql): expand/contract with a sync trigger in each direction; the existing rows are copied in batches, without a transaction; the breaking script drops the triggers and the old column, once, in the breaking deployment.
- [`007.setup.test.sql`](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Migrations/007.setup.test.sql), [`007.phones-moved.test.sql`](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Migrations/007.phones-moved.test.sql), [`007.old-app-writes-are-synced.test.sql`](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Migrations/007.old-app-writes-are-synced.test.sql), [`007.new-app-writes-are-synced.test.sql`](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Migrations/007.new-app-writes-are-synced.test.sql): [migration tests](../unit-testing/migration-tests.md) of the data move and of the sync triggers, one for each direction.
- [`008.migration.sql`](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Migrations/008.migration.sql), [`008.breaking.sql`](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Migrations/008.breaking.sql): a column with a unique index is renamed without a long lock of the table. The migration adds the new column, builds its index online and copies the names in batches; one trigger keeps both columns equal. The breaking script changes only the metadata: its check constraint is added `with nocheck`, so it does not read the table. The [tests](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Migrations/008.setup.test.sql) check the copy and the writes of both applications.
- [`004.migration.settings.json`](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Migrations/004.migration.settings.json): a migration without a transaction for online index creation, with its own timeout. Its [`004.migration.sql`](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Migrations/004.migration.sql) is re-runnable (`if not exists`), because after a failure the next deployment runs it again from the start.
- [`Code/dbo/stored-procedures`](https://github.com/zacoders/DbLive/tree/main/src/Demo/DemoMSSQL/Scripts/Code/dbo/stored-procedures): one procedure with `rows`, `has-rows` and `row-count` tests, and a breaking script that drops its old versions.
- [`Code/sales/GetOrdersByStatus.test.sql`](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Code/sales/GetOrdersByStatus.test.sql): `rows-unordered`, for a procedure that promises no order of its rows.
- [`Code/sales/AddOrder.rejects_zero_quantity.test.sql`](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Code/sales/AddOrder.rejects_zero_quantity.test.sql): `expect`, a test of an error of [the procedure](https://github.com/zacoders/DbLive/blob/main/src/Demo/DemoMSSQL/Scripts/Code/sales/AddOrder.sql).
- [`Tests/Orders`](https://github.com/zacoders/DbLive/tree/main/src/Demo/DemoMSSQL/Scripts/Tests/Orders): shared test data in `setup.test.sql`.
