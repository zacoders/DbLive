# Migrations

Migrations change the **internal state** of the database: tables, columns, indexes, data. Each version is applied once per database and is never applied again. File naming is described in [Project Structure](../project/structure.md#file-names).

## Rules of thumb

1. **Never edit a migration after it has been applied** to a shared database. Add a new version instead.
2. **Never delete an applied migration or change its version.** A build without an applied version [fails](#which-migrations-run) with `DatabaseAheadOfProjectException`.
3. **Only expand.** A migration must keep the running application working: add tables, nullable columns or columns with defaults ([not every default on a large table](zero-downtime.md#step-1-write-a-backward-compatible-migration)), indexes, sync triggers. Put drops and renames of things the application still uses into the version's [breaking script](breaking-changes.md). Then the previous application runs on the new schema too, and a release is [rolled back](#roll-back-a-release) without touching the database.
4. **Fix a wrong migration with a new one.** DbLive has no undo scripts.
5. **Test a migration that moves or changes rows** with a [migration test](../unit-testing/migration-tests.md): in every other test it runs on empty tables, where a wrong `insert ... select` passes.
6. **Do not read what an earlier version drops.** A migration works [with and without the earlier breaking scripts](breaking-changes.md#with-and-without-the-earlier-breaking-scripts).

## Which migrations run

At the start of every deployment DbLive records all migration files of the project in `dblive.migration`. A version is **pending** when its migration item is not marked `applied`. All pending versions run in ascending version order, including versions lower than the highest applied one: a branch merged later with an older timestamp is still applied. Matching is by version and type, never by path, so you can reorganise the `Migrations` folder freely. DbLive stores the checksum of each file, not its content: the project is the source of the scripts.

Every version applied to the database must be in the project. DbLive checks it at the start of every deployment (also a breaking-only one), before it records the migration files; if the database has applied versions the project lacks, the deployment fails with `DatabaseAheadOfProjectException`, which names those versions (the message the first 20, the `Versions` property all of them), before any of your scripts runs. Either an older build is deployed, and DbLive does not roll back a database (see [Roll back a release](#roll-back-a-release)), or migration files were deleted from the project: restore them.

For each pending version DbLive:

1. reads its settings file, `<name of the script>.settings.json` ([item settings](../project/configuration.md#item-settings)), if any;
2. opens a transaction with the script's isolation level and timeout, unless its `TransactionWrapLevel` is `None` (or the project's `Deployment` transaction is already open);
3. runs the migration script and marks it `applied`;
4. commits.

If a script fails, the deployment stops with `MigrationDeploymentException` (the message names the file and contains the SQL error, or the cause of a timeout; the provider's exception is inside its inner exception) and that version is not marked as applied. With the default `Migration` level, earlier versions stay committed, and the next deployment continues where this one stopped. A script that ran without a transaction may have been applied partly; the next deployment runs it again from the start, so it must be re-runnable.

On SQL Server, scripts may contain `GO` batch separators. On PostgreSQL, a file is sent as one multi-statement command.

### No COMMIT or ROLLBACK in a script

A script that runs in a transaction must not end it. DbLive cannot stop it (no database server lets a tool forbid `COMMIT` or `ROLLBACK` in the session the script runs in), so it checks afterwards: it compares the ID of the transaction before and after the script, and fails the deployment with `The script ended the transaction that DbLive runs it in: ...`. The migration is not marked as applied, and what the script ran after the end of the transaction is rolled back. What its `COMMIT` committed stays, and the next deployment runs the script again on top of it.

The usual causes:

- PostgreSQL: `BEGIN; ... COMMIT;` around the script. `BEGIN` inside a transaction is only a warning, and `COMMIT` commits the transaction of DbLive. Remove both.
- SQL Server: a `CATCH` block with `if @@trancount > 0 rollback` that does not rethrow the error, or a procedure that does it. Rethrow the error with `throw`.

A migration that must commit by itself, for example to commit a large data change in batches, gets `"TransactionWrapLevel": "None"` in its [item settings file](../project/configuration.md#item-settings), and must be re-runnable. The [deployment test](../unit-testing/deployment-tests.md) finds a script that ends its transaction before the release.

### No transaction left open

On SQL Server a script must commit every transaction it begins, and so must every procedure it calls, also a script with `TransactionWrapLevel: None`. A `BEGIN TRANSACTION` without `COMMIT` raises no error by itself: the connection goes back to the pool with the transaction open, and SQL Server rolls it back later, when the session is reused. The deployment would succeed and lose what the script did. DbLive compares `@@trancount` before and after every script and fails it with `The script left a transaction open: ...`; it rolls the transaction back at once. A procedure that leaves a transaction open, called by a script without a transaction of DbLive, fails the script with error 266 of SQL Server instead (`Transaction count after EXECUTE indicates a mismatching number of BEGIN and COMMIT statements.`), and DbLive rolls that transaction back too. In a transaction of DbLive nothing of the script stays, since SQL Server cannot roll back a nested transaction alone; a script without a transaction keeps what it ran before `BEGIN TRANSACTION`. The rollback of a long script can take longer than `Command Timeout` of the connection string, 30 seconds by default: DbLive then fails with the same message, which says so, and SQL Server goes on with the rollback and keeps its locks until it ends. The migration is not marked as applied, and the next deployment runs it again. Remove `BEGIN TRANSACTION` from a script that runs in a transaction of DbLive, and give every path of a procedure its `COMMIT`.

On PostgreSQL `BEGIN` inside a transaction of DbLive is only a warning. A script without a transaction (`TransactionWrapLevel: None`; BeforeDeploy and AfterDeploy scripts and the breaking scripts of the Code folder, unless the project uses `TransactionWrapLevel: Deployment`) that runs `BEGIN` without `COMMIT` leaves its session in a transaction block, which Npgsql would roll back without an error when the connection goes back to the pool, also the statements before `BEGIN` in the same file. DbLive checks the session after the script and fails it with `The script left a transaction open: ...`; it rolls the block back at once, and only what the file committed before `BEGIN` stays. End such a `BEGIN` with `COMMIT` in the same file, or remove it: the file is one command, which runs in one implicit transaction.

### NOEXEC and SHOWPLAN

With some `SET` options SQL Server does not run the statements after them, and raises no error. DbLive turns them off after every script, so they do not reach the next one.

`SET NOEXEC ON` skips the rest of a script that has several `GO` batches:

```sql
if exists (select * from dbo.Settings where Name = 'Migrated') set noexec on;
go
-- skipped when the condition is true
insert into dbo.Settings (Name) values ('Migrated');
```

The migration is marked as applied, and `set noexec off` at the end is not needed. A `COMMIT` after `NOEXEC` is skipped too: a script that begins its own transaction before it fails with `The script left a transaction open: ...`.

`SET SHOWPLAN_XML ON` (also `SHOWPLAN_ALL` and `SHOWPLAN_TEXT`) returns the query plans of the statements after it instead of running them. It is usually left in a script after a look at a plan, so the deployment fails with `The script left SHOWPLAN on: ...`, and the migration is not marked as applied. Remove the statement and deploy again.

### EXECUTE AS and REVERT

On SQL Server a script that runs `EXECUTE AS USER` or `EXECUTE AS LOGIN` must go back with `REVERT`. SQL Server raises no error when it does not, but it ends the session when the next script gets it. So the deployment fails with `The script did not go back to its user: ...`, and the migration is not marked as applied. In a transaction of DbLive nothing of the script stays; with `TransactionWrapLevel: None` all of it stays, and the next deployment runs it again.

Add `REVERT` in the database where `EXECUTE AS` ran, and do not use `WITH NO REVERT`. After `WITH COOKIE INTO @c` it is `REVERT WITH COOKIE = @c`. `EXEC ('...') AS USER = '...'` goes back by itself.

### No SQL test in a migration

A migration that returns a result set whose first column is `assert` or `expect` is a [test under a wrong name](../unit-testing/index.md#a-test-under-a-wrong-name), for example `002.users-check.sql`. It fails with `The script is a SQL test: ...`, its rows are rolled back, and it is not marked as applied. Move it to the `Tests` folder. A [test of a migration](../unit-testing/migration-tests.md) is named `002.users-check.test.sql`, next to the migration of version 2.

## Checksums

Before deploying, DbLive compares every **applied** migration and breaking script with the file in the project. The checksum covers the text, including whitespace and comments, but not line endings: a Windows checkout (CRLF) and a Linux checkout (LF) of the same file have the same checksum.

| Situation | Result |
|-----------|--------|
| Files unchanged | Deployment continues. |
| Applied file changed, `MigrationChecksumMode: Strict` (default) | `MigrationChecksumMismatchException` listing the files. Nothing is deployed. |
| Applied file changed, `MigrationChecksumMode: Warn` | A warning per file; deployment continues. |
| Applied file changed, `RepairMigrationChecksums = true` | The stored checksums are replaced by the current ones; deployment continues. |

Files that are not applied yet can be edited freely; DbLive stores their new checksum. That includes the breaking script of a version whose breaking phase has not run yet.

Use `RepairMigrationChecksums` only when the database already matches the files, for example after a comment-only change:

```csharp
await deployer.DeployAsync(DeployParameters.Default with { RepairMigrationChecksums = true });
```

## Roll back a release

DbLive has no undo scripts and does not roll back a database. A release is rolled back like this:

- **Before the breaking phase, roll back the application and keep the database.** Migrations only add, so the previous application runs on the new schema, and the old versions of procedures (`GetUser_v1`) are still there: DbLive never drops code, and only the [breaking phase](breaking-changes.md) drops old versions. The database serves both versions of the application. Do not deploy the previous build of the database: it lacks the new versions, so it fails with `DatabaseAheadOfProjectException` and changes nothing.
- **A bug in a code object**: revert the file in git and deploy a new release. Code is [deployed by state](code.md): the reverted file differs from what was deployed, so it runs, and the old version of the object is back. A file the release had deleted runs again when it comes back.
- **A wrong migration**: fix it with a new migration. Never edit or delete an applied one.
- **A release that upgraded DbLive**: when the release notes of the new DbLive version say that older versions can no longer deploy the database, the previous build fails with `DatabaseRequiresNewerDbLiveException` and changes nothing, also when the release has no migrations of its own (see [The DbLive version a database requires](index.md#the-dblive-version-a-database-requires)). Roll back the application and keep the database.
- **The breaking phase is the point of no return.** It drops what the previous application uses. Run it only when the release is confirmed, and never for a release whose application was rolled back: no check can see that case, because the code of the release is still deployed. After the breaking phase, fix forward with a new release, or restore a backup.

A release that adds no migration version (code only) and does not upgrade DbLive past such a version can also be rolled back by deploying the previous build: it redeploys the code of that build. Never run the breaking deployment of the newer build afterwards: its [guard](breaking-changes.md) does not see this case when the newer build only deleted code files.

Why no undo scripts: before the breaking phase the database needs no rollback; after it, an undo would restore the structure but not the data the breaking scripts dropped; and an undo of a migration would drop the data written since the migration ran. A file `<version>.undo.sql`, `<version>.<name>.undo.sql` or `<version>.undo.settings.json` in `Migrations` fails the deployment with `UndoNotSupportedException` before anything runs: delete it.

## Version numbers

Sequential numbers (`001`, `002`) work for a single developer. In a team, two branches easily pick the same number, which ends in `DuplicateMigrationItemException`. Use UTC timestamps instead:

```
20260808104925.create-users.sql
```

and enforce the format in `settings.json`:

```json
{ "EnforceTimestampVersion": true }
```

## Long-running migrations

A migration that runs inside a transaction is limited by `MigrationTimeout`, 12 hours by default (see [Timeouts](../project/configuration.md#timeouts)), and holds its locks until it commits: a large index build or data backfill blocks the tables it touches for the whole migration, and the application waits. Give such a script its own version with `"TransactionWrapLevel": "None"` in its [settings file](../project/configuration.md#item-settings) (and a `Timeout` that fits). Without the transaction an online index build (`with (online = on)` on SQL Server Enterprise and Developer editions and Azure SQL, `create index concurrently` on PostgreSQL) and an update in batches that commit one by one lock a table only briefly, and the database stays online while the migration runs. On PostgreSQL a file with several statements still runs as one implicit transaction: keep `create index concurrently` alone in its file, and commit the batches in a `do` block (see [Item settings](../project/configuration.md#item-settings)). The copy of the rows into a new column or table is not a version of its own: it stays at the end of the migration that creates the sync triggers, see [Zero-downtime deployment](zero-downtime.md). A failed script without a transaction stays partly applied, and the next deployment runs it again from the start: make it re-runnable. A failed `create index concurrently` leaves an invalid index that `if not exists` skips: drop it in a `BeforeDeploy` script ([example](../project/configuration.md#item-settings)).

## Errors

| Exception | Cause |
|-----------|-------|
| `InvalidMigrationVersionException` | The version is not digits only (also a file such as `config.json` in `Migrations`), is larger than 9223372036854775807, or is not `yyyyMMddHHmmss` with `EnforceTimestampVersion`. The message names the file by its relative path. |
| `DuplicateMigrationItemException` | Two files with the same version and type, in any subfolders (`001.migration.sql` and `Old/1.users.sql` count). The message names both files. |
| `MigrationItemMustExistsException` | A breaking file, a settings file or a test without a migration file of the same version. Also a migration of DbLive 2 whose name is a test or a breaking script now, `005.phones.test.sql`, `005.phones.breaking.sql`: rename it to `005.phones-test.sql`. The message names the files of the version and the new name. |
| `InvalidScriptNamesException` | Files of any project folder have a name that is not in the [format](../project/structure.md#file-names): `007.b.drop-phone.sql`, `007.phones.up.sql`, `007.setup.tests.sql`, `007.settings.json`, `Code/GetUser.tests.sql`. The message lists all of them with the right names. A renamed migration does not run again. |
| `MigrationTestFilesException` | A migration test without `<version>.setup.test.sql`, a setup without a test, or two setups of one version. The message names the file to add or to remove. |
| `UndoNotSupportedException` | An undo script or its settings file (`005.undo.sql`, `005.phones.undo.sql`, `005.undo.settings.json`): DbLive has no undo scripts. Delete the file. |
| `MigrationSettingsWithoutScriptException` | A settings file without its script, for example `004.breaking.settings.json` without `004.breaking.sql`. |
| `InvalidMigrationItemSettingsException` | An item settings file with an unknown key (also the old `MigrationTimeout`) or `"TransactionWrapLevel": "Deployment"`. |
| `MigrationChecksumMismatchException` | An applied file was changed. |
| `DatabaseAheadOfProjectException` | Applied versions are missing from the project: an older build is deployed, or migration files were deleted. See [Roll back a release](#roll-back-a-release). |
| `MigrationDeploymentException` | A script failed or ran longer than its `Timeout`; see the SQL error or the timeout in the message. |
