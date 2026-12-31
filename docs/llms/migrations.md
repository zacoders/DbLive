# DbLive: migrations and their tests

> One file of the DbLive reference for AI agents. Read https://zacoders.github.io/DbLive/llms.txt first: it has the hard rules ("rule 14") and says when to open which file.
> Sections by file, `https://zacoders.github.io/DbLive/llms/<file>`: `code.md` 6, 7, 18.6; `csharp-api.md` 11.1, 11.2, 11.3, 11.4, 11.5; `database.md` 15, 16; `deployment.md` 10, 12, 18.8; `docker-image.md` 19; `exceptions.md` 17.1; `files-and-settings.md` 4, 9; `migrations.md` 5, 8.6, 18.3, 18.4, 18.7, 18.9; `project.md` 2, 3, 14, 18.1, 18.2, 18.10, 18.11; `rename-column.md` 18.5; `running-tests.md` 8.2; `test-failures.md` 17.2; `test-frameworks.md` 11.6, 13, 18.12; `writing-tests.md` 8.1, 8.3, 8.4, 8.5.

## 5. Migrations

### 5.1 File name grammar

```
<version>.<name>.sql                   a migration; also <version>.migration.sql and <version>.<name>.migration.sql
<version>.breaking.sql                 the breaking script of that version; also <version>.<name>.breaking.sql
<version>.<name>.settings.json         the settings of the script <version>.<name>.sql (Section 9.3)
<version>.<name>.test.sql              a test of the migration of that version (Section 8.6); a deployment does not run it
<version>.setup.test.sql               the data of the tests of that version
```

The type is the last part, as in every folder; Section 4.1 has all names and the wrong ones.

- `<version>`: the first dot-separated part, digits only, parsed as a 64-bit integer (`long`) the same way in every culture. `001`, `1`, `20260808104925` are valid; a sign or a space (`+001`, `-5`, ` 001`) is not, nor a number larger than 9223372036854775807 (`long.MaxValue`). `001` and `1` are the **same** version.
- `<name>`: free text without dots, informational only (stored in the database). A migration may have a name, the type `migration` or both; a breaking script needs its type. The word of a type is not a name: `migration`, `breaking`, `test` and the short forms of DbLive 2, `m`, `b`, `t`. `setup` with `.test.sql` is the data of the tests; `007.setup.sql` and `007.tests.sql` are migrations.
- Every version has one migration, at most one breaking script, and a settings file at most for each of the two. An applied script is found by `(version, type)`, so renaming it changes nothing in the database (Section 5.2).
- `undo` and `u` are reserved: DbLive has no undo scripts (Section 18.8). A file with `undo` or `u` as the first or the last part after the version, with the extension `.sql` or `.json` (`005.undo.sql`, `005.u.sql`, `005.phones.undo.sql`, `005.undo.settings.json`), fails the deployment before anything runs with `UndoNotSupportedException`, which names the file: delete it. It is not read as a migration, which would undo its own version. Other extensions are not read (`005.undo.txt` is ignored, like any `.txt` file in `Migrations`), and `005.undo-orders.sql` is a migration.
- A settings file belongs to one script and needs that script: `<version>.breaking.settings.json` without a breaking script of that version is an error. Settings files of one version do not inherit from each other (Section 9.3).

Examples:

```
001.migration.sql                       Migration v1
002.orders.sql                          Migration v2, name "orders"
002.breaking.sql                        Breaking v2
004.migration.sql                       Migration v4
004.migration.settings.json             settings of 004.migration.sql
005.phones.sql                          Migration v5, name "phones"
005.drop-phone.breaking.sql             Breaking v5, name "drop-phone"
005.drop-phone.breaking.settings.json   settings of 005.drop-phone.breaking.sql
20260808104925.create-users-table.sql   Migration v20260808104925
007.setup.test.sql                      data for the tests of Migration v7
007.phones-moved.test.sql               a test of Migration v7
```

Errors raised while reading the project. The names are checked on every read of it, so they also fail the discovery of `[SqlFact]` and `RunAllTestsAsync`:

| Situation | Exception |
|---|---|
| Version part is not digits only (also `+001.migration.sql`, `config.json`, `readme.sql`, a macOS `._001.migration.sql`) | `InvalidMigrationVersionException` (message names the file and the version part) |
| Version larger than 9223372036854775807 (`12345678901234567890.migration.sql`) | `InvalidMigrationVersionException` (`The version '...' is larger than 9223372036854775807.`) |
| An undo script or its settings file (`005.undo.sql`, `005.phones.undo.sql`, `005.undo.settings.json`) | `UndoNotSupportedException` (message names the file) |
| A name that Section 4.1 does not have, a settings file that has not the name of its script | `InvalidScriptNamesException` (message lists all such files of the project, each with its right name) |
| Two files with the same version and type, in any subfolders (also `001.migration.sql` + `Old/1.users.sql`) | `DuplicateMigrationItemException` (message names both files) |
| A version has breaking/settings/tests but no migration file. Also a migration of DbLive 2 named `005.phones.test.sql` or `005.phones.breaking.sql`, which is a test or a breaking script now | `MigrationItemMustExistsException` (message names the files of the version, and for such a file the name that makes it a migration again: `005.phones-test.sql`) |
| A test without `<version>.setup.test.sql`, a setup without a test, two setups of one version | `MigrationTestFilesException` (message names the file to add or to remove, for every version) |
| A settings file without its script (`004.breaking.settings.json` without a breaking script) | `MigrationSettingsWithoutScriptException` |
| A settings file with an unknown key (also the old `MigrationTimeout`), a wrong value (`null`, an enum value that is not the name of a value, such as a number `7` or `"7"`, a `Timeout` that is not `"hh:mm:ss"` or `"d.hh:mm:ss"`), invalid JSON, or `"TransactionWrapLevel": "Deployment"` | `InvalidMigrationItemSettingsException` (message names the file) |
| `EnforceTimestampVersion: true` and the version is not `yyyyMMddHHmmss` (14 digits as written, so a leading zero fails: `020260808104925`; valid date, year from 2000 to next month's year) | `InvalidMigrationVersionException` |

Version strategy: sequential numbers (`001`, `002`) are fine for one developer. For teams, use timestamps (`yyyyMMddHHmmss`, UTC) and set `"EnforceTimestampVersion": true` to avoid collisions between branches.

### 5.2 Which migrations are applied

- A version is pending when its Migration item is not `applied` in `dblive.migration`.
- All pending versions are applied in ascending version order, **including versions lower than the highest applied one** (a branch merged later with an older timestamp still gets applied). There is no "out of order" check.
- Subfolders are irrelevant to matching: items are matched by `(version, type)`, so moving old migrations into `Migrations/Old/` is safe. The row of a moved migration keeps its old `relative_path` and `name` (Section 15).
- At the start of every deployment, all migration items found in the project are recorded in `dblive.migration` (status `none`) before anything runs. Items that are not applied yet are updated in place when their file changes. Only the hash is stored, not the content: the project is the source of the scripts. Rows of items deleted from the project stay; nothing runs them, because the migration and breaking phases and the checksum validation take the scripts and their settings from the project.
- **The project must have every version applied to the database.** At the start of every deployment (whatever the `DeployParameters`, also a `Breaking` run), after the self-deployment and before the checksum validation (Section 12), DbLive compares the applied versions with the project. Applied versions the project lacks → `DatabaseAheadOfProjectException` (`Versions`: all of those versions, ascending; the message names the first 20): no migration row is written and no script of the project runs. Causes: an older build is deployed (DbLive does not roll back a database: roll back the application and keep the database, Section 18.8), or migration files were deleted from the project (restore them). A version whose Migration item was recorded but never applied (a failed migration) does not count.

### 5.3 Execution of a migration version

Rule: each item (migration, breaking) is one unit: its own transaction, by its own settings (Section 9.3). After any item the database is consistent at the version level, so a deployment may stop between items and continue later.

For each pending version, in order:
1. Effective settings of the Migration item = its settings file (`007.phones.settings.json` for `007.phones.sql`, Section 9.3), if present, over the project `settings.json`, key by key.
2. Open a transaction with the effective `TransactionIsolationLevel` and `Timeout` if the effective `TransactionWrapLevel` is `Migration` (default). With `None`, no transaction. With project-level `Deployment`, the item runs inside the deployment transaction (an item `None` then logs a warning and has no effect).
3. Execute the Migration item; the script gets the same isolation level (without a transaction it is set on the connection, Section 9.3) and the same `Timeout`, the timeout of the whole file (Section 10). Mark it `applied`.
4. Commit.

The migration script and its status update are committed together. A script that ends that transaction itself (`COMMIT`, `ROLLBACK`) fails (Section 10): it is not marked `applied`, what it ran after the end is rolled back, and what its `COMMIT` committed stays. A migration that is a SQL test under a wrong name fails too (Section 8.1). If a migration fails, the deployment stops with `MigrationDeploymentException` (the message names the file and contains the SQL error, or the cause of an error that does not come from the server, such as a timeout: `Execution Timeout Expired. The script ran longer than its timeout of 12:00:00.`; the inner exception is the `DbLiveSqlException`, an `ExecutionTimeoutException` for a timeout); earlier versions stay committed (with the default `Migration` level). A failed item is not marked `applied`, so the next deployment runs the **whole** script again: an item with `TransactionWrapLevel: None` must be re-runnable (`if not exists`, `drop ... if exists`, `create index concurrently if not exists` with a BeforeDeploy script that drops the index if it is invalid, Section 18.7).

The `[SqlDeployFact]` deployment test runs the breaking script of every migration once, as production does (Section 13.3): it does not test that a script with `TransactionWrapLevel: None` that failed halfway can run again.

### 5.4 Checksums

Before anything is deployed, every **applied** item (migration, breaking) is compared with the project file by `(version, type)`:
- Hash: XxHash64 of the file text (UTF-8) with CRLF replaced by LF. Any change, including whitespace and comments, is a mismatch; CRLF/LF line endings are not.
- `MigrationChecksumMode: "Strict"` (default): throws `MigrationChecksumMismatchException` listing the files.
- `MigrationChecksumMode: "Warn"`: logs a warning per file and continues.
- `DeployParameters.RepairMigrationChecksums = true`: overwrites the stored hashes with the current file hashes and continues. Use only when the database already matches the files (for example after a comment-only edit).
- Items not applied yet (for example the breaking script of a version whose breaking phase has not run) can be edited freely; the new hash is saved.
- Settings items are never checksum-validated.

Line endings: a Windows checkout (CRLF, `core.autocrlf=true`) and a Linux checkout (LF) of the same file have the same hash, so one database can be deployed from both; no `.gitattributes` is needed. Only CRLF is normalized: a lone CR or a Unicode line separator is a change. Scripts run with the line endings of the file. Migration hashes stored by DbLive versions that hashed the raw text still match the same file with either line endings; they are not rewritten. A code file is compared with the current hash only: a code file that DbLive 1.x deployed from a CRLF checkout runs once more on the first deployment with DbLive 2.0, and its row gets the current hash.

### 5.5 Breaking phase and breaking items of migrations

The breaking phase runs only when `DeployParameters.DeployBreaking = true`, after migrations and code, in this order:

1. **Guard.** Every code file of the project (Section 6) must have an `applied` row in `dblive.code` with its current content hash: the normal deployment of this build completed. Otherwise the deployment fails with `CodeNotDeployedException` (`Count`: how many code files differ; `RelativePaths`: the first 5 by path; the message names them and says to deploy with `DeployParameters.Default` first) and no breaking script runs, neither of the Code folder nor of migrations. The check is the one the code deployer uses to skip a file (`[hash match]`). A run that also deploys code (`DeployCode = true`) stops at a failed code file before the breaking phase, so the guard always passes there; a project without code files always passes. It catches the breaking stage of build N+1 started although its `Default` run failed in the code phase (migrations of N+1 committed, then a code file failed). Only code files are checked: a `Default` run that failed earlier (in BeforeDeploy, or in a migration after the migrations before it were committed) or did not run is caught only when build N+1 added or changed a code file. When it did not, the guard passes, and the breaking phase runs every breaking script of the Code folder and the breaking scripts of the migrations that are applied. DbLive does not guard against this operator mistake: never start the breaking phase unless the `Default` run of the same build succeeded. It does not check that the release is still the current one: after a rollback of the application the code of N+1 stays deployed, and after a later release that brought deleted code files back (a `git revert`, or the previous build of a code-only release) every code file of N+1 can still match. Never start the breaking phase of a release that was rolled back or replaced (Section 18.8).
2. **Breaking scripts of the Code folder**, all of them, every time (Section 6.1).
3. **Breaking items of migrations**, below.

Breaking items of migrations:
- Applied for every version whose Migration item is `applied` and whose Breaking item is not `applied`, in version order. A breaking script of a version whose migration has not been applied is never run.
- Each breaking script runs **in its own transaction** (version by version), by its settings file (`<version>.breaking.settings.json` for `<version>.breaking.sql`) over the project settings. The migration's settings file is not used for the breaking script. If one fails, the breaking scripts of lower versions stay applied. One that is a SQL test fails (Section 8.1).
- Once applied, a breaking file is checksum-protected like a migration.
- When none is pending, the log says `No migration breaking scripts to apply.`

**A migration works with the breaking scripts of the earlier versions applied and without them.** Production has both states: applied when the versions came with different releases, not applied when they are in one release or the breaking phase was postponed. DbLive does not know the releases. A migration that reads a column which the breaking script of an earlier version drops works in one release with it and fails later, on a database that got the versions one by one: put the drop into the breaking script of the version that reads the column last (`007.breaking.sql`, not `005.breaking.sql`). An applied breaking script stays as it is. Without them is the state of every new database: all migrations run before the first breaking script (`[SqlFact]`, `[SqlDeployFact]`). With them only a migration test runs (Section 8.6).

### 8.6 Tests of a migration

A migration that moves or changes rows is tested on rows prepared for it: the data in the schema before the migration → the migration → the check. No other test does it: every test database is new, so the migrations run on empty tables, and the SQL tests of `Tests/` and `Code/` insert their rows after all of them.

```
Migrations/
  007.migration.sql
  007.breaking.sql
  007.setup.test.sql                        the data, for all tests of version 7
  007.phones-moved.test.sql                 a test
  007.old-app-writes-are-synced.test.sql    another test on the same data
```

```sql
-- 007.migration.sql
create table dbo.PersonPhones (PersonId int not null, Phone nvarchar(20) not null);
go
insert into dbo.PersonPhones (PersonId, Phone)
select PersonId, Phone from dbo.Person where IsActive = 1;   -- two mistakes: inactive persons are left out, and a phone may be null
```

```sql
-- 007.setup.test.sql: runs before migration 7, so it uses the columns that the tables have there
insert into dbo.Person (PersonId, Name, Phone, IsActive)
values (1, 'Ann', '111', 1), (2, 'Bob', null, 1), (3, 'Eve', '333', 0);
```

```sql
-- 007.phones-moved.test.sql: runs after migration 7
select PersonId, Phone from dbo.PersonPhones;
select 'rows-unordered' as assert;
select * from (values (1, '111'), (3, '333')) v (PersonId, Phone);
```

The test first fails at the migration (`Cannot insert the value NULL into column 'Phone'`), then, with `and Phone is not null` added, at the check (`Expected rows not found: 1`, the row of Eve). It passes with `where Phone is not null`.

Each test runs in a new database of its own (`RunTestAsync` of the tester of a test database, so `[SqlFact]` and the recipes for other frameworks run it without a change of their C#):

1. Create a database, from the fixture builder of the test class.
2. Deploy the earlier versions, as an earlier release: BeforeDeploy, all migrations below version 7, then all their breaking scripts.
3. Run `007.setup.test.sql` in a transaction and commit it (SQL Server: `GO` allowed). Timeout `UnitTestItemTimeout`, isolation `TestsTransactionIsolationLevel`.
4. Deploy version 7: BeforeDeploy, then the migration with its own settings file, committed as in production. Its breaking script does not run.
5. Run the test as a SQL test (Sections 8.2, 8.3): in a transaction that is rolled back, with `assert` or `expect`, on SQL Server without `GO`.
6. Drop the database. With `dropDatabaseOnDispose: false` (`dropDatabaseOnComplete` of the fixture) it stays, and the output of the test has its name.

Rules:
- **A test and its setup come in a pair**, bound to the migration by the version number: in any subfolder of `Migrations`, `7.x.test.sql` belongs to `007.migration.sql`. A version has one setup and any number of tests. The errors: Section 5.1.
- **No project code**: the code objects, the breaking scripts of `Code/` and AfterDeploy do not run, so a trigger of `Code/` does not fire and reference data of AfterDeploy is not there. A breaking script of an earlier version that uses an object of `Code/` fails.
- **Put rows into the setup that the migration could lose or fail on**: a NULL, a duplicate, an inactive row, a row without its parent. Rows that the migration leaves out are lost in production without an error, and its breaking script drops the only copy.
- **Rows of earlier migrations are there too.** Give the rows of the setup ids of their own, and select only them in the test. A test that needs only the rows of a migration still has a setup, with a comment in it.
- **The files can be edited or deleted at any time**, also after the migration was applied: no checksum, no row in the `dblive` tables. Delete them when every production database has the migration; git keeps them. An applied migration does not change, so the test only takes time then.
- A foreign key needs its parent rows: insert them, or switch the key off in the setup (`alter table dbo.Orders nocheck constraint all` on SQL Server; the migration then sees it switched off too).
- `TransactionWrapLevel: None` can be tested (`create index concurrently`, `alter database`, batches with `commit`). On PostgreSQL the test can use an enum value that the migration added.
- **The sync triggers of an expand/contract migration** (Section 18.5) are tested here only, in both directions: the test writes the old column, as the previous application does, and reads the new one, then the other way round. A SQL test of `Tests/` also runs after the breaking phase, where the old column is gone. Examples: `007.old-app-updates-are-synced.test.sql`, `007.old-app-inserts-are-synced.test.sql`, `007.new-app-updates-are-synced.test.sql` and `007.new-app-inserts-are-synced.test.sql`, and for a column that moves to another table `007.old-app-deletes-are-synced.test.sql`, in `src/Demo/DemoMSSQL/Scripts/Migrations/` of the DbLive repository.
- **See the test of a copy fail once**: take the copy out of the migration and run it.

The error message names the version and the step. When the setup fails, it lists the columns, the foreign keys and the checks of the tables that the file names, because no file of the project has the schema before version 7:

```
The test of migration 7 failed at its data, 'Migrations/007.setup.test.sql'. The file runs before the migration, in the schema of the earlier versions with their breaking scripts.
Msg 207, Level 16, State 1, Line 1
Invalid column name 'Id'.
The tables it names:
dbo.Person
  PersonId int not null
  Name nvarchar(50) not null
  ...
```

| The message | Where it failed |
|---|---|
| `The test of migration 7 failed before its data: ...` | The deployment of the earlier versions, or one of their breaking scripts |
| `... failed at its data, '<setup file>'. ...` | `007.setup.test.sql`. The migration did not run |
| `... failed at the migration, on the data of '<setup file>'. ...` | `007.migration.sql`: all tests of the version fail with it. `Invalid column name` of a column that exists on a new database: the breaking script of an earlier version drops it (Section 5.5) |
| `... failed at the check, '<test file>', after the migration.` | The assertion or the script of the test |

**`RunAllTestsAsync` does not run them**, and so neither does the deployment test (`[SqlDeployFact]`): it works on one deployed database. It logs `The tests of the migrations are not run here: N. ...`. A project needs `[SqlFact]`, or a test case per `DbLiveSqlTests.Get` in another framework, to run them. `RunTestAsync` of a tester from `DbLiveBuilder.CreateTester()` fails with `NotSupportedException` for such a path: it never creates a database on that server.

Time: a deployment of the migrations per test. Measured in Docker with small generated migrations: 10 migrations about 1 s on SQL Server and 0.3 s on PostgreSQL, 300 migrations 6 s and 3 s. Leave them out of a run with a filter: `dotnet test --filter "DisplayName!~Migrations/"` (MSTest: `Name!~Migrations/`).

What they do not show:
- Data that nobody thought of. Run a complex move on a copy of production too.
- How long the migration takes and what it locks on a large table (Section 18.7).
- What the breaking script does to the data: it does not run. There is no test of a breaking script.
- A migration without a test: it runs on empty tables, so a `not null` column without a default passes. That mistake stops the release, it does not lose data.
- A mistake that needs both rows and a breaking script that has not run yet: the sync trigger of version 6 still fires during migration 7 when both are in one release.
- `[SqlFact]` deploys the whole project first, so a broken later migration fails the migration tests too.

### 18.3 Add a table
`Migrations/<v>.create-orders.sql` with `create table ...`. Add a procedure in `Code/` and a test next to it.

### 18.4 Add a column (no downtime)
Migration: add a nullable column, or a non-null column with a default. Update procedures in `Code/` (new version name if the contract changes). The previous application keeps working: it does not know the column. To rename or move a column: Section 18.5.

On a large table a `not null` column with a default can block every query until all rows are written (seconds for a few million rows):
- SQL Server Standard edition: any default. Enterprise and Developer: only a default with a value per row, `newid()`.
- PostgreSQL: a volatile default, `gen_random_uuid()`, and `bigserial`. Not a constant or `now()`.

There add a nullable column with a default for new rows only, which writes no rows:
```sql
-- SQL Server, without "with values"
alter table dbo.Orders add Source int null constraint DF_Orders_Source default 0;
-- PostgreSQL, in two statements
alter table orders add column token uuid;
alter table orders alter column token set default gen_random_uuid();
```
The existing rows keep `null`: handle it in the code, or fill them in batches in a later version (Section 18.7). No `not null` afterwards, it reads the whole table under a lock; a check constraint as in Section 18.5 does not.

### 18.7 Long-running index / data backfill
Own migration version, `<v>.<name>.sql`, with `<v>.<name>.settings.json` `{ "TransactionWrapLevel": "None", "Timeout": "01:00:00" }`. Why: a transaction holds every lock until the migration commits, so the touched tables are blocked for the whole migration; without it each statement commits and releases its locks, and the database stays online. SQL Server: `with (online = on)`, on Enterprise and Developer editions and Azure SQL; Standard edition fails with Msg 1712, leave the option out there: the build then blocks writes to the table while it runs (a clustered index: reads too). The first index of a view has no online build (Msg 1967): Section 16. PostgreSQL: `create index concurrently if not exists ...`, alone in its file. Make it re-runnable, because a failure leaves it partially applied and the next deployment runs the whole script again. SQL Server: `if not exists (select * from sys.indexes where object_id = object_id('dbo.Orders') and name = 'IX_Orders_CustomerId')` before `create index`. Not by the name alone: the name of an index is unique only within its table, so the guard finds an index of the same name on another table, the migration is marked `applied` and the index is never built. On PostgreSQL a failed or cancelled concurrent build leaves an invalid index (`pg_index.indisvalid = false`, PostgreSQL behavior), and `if not exists` skips it on the next run: the deployment succeeds and the index stays invalid (unused by queries, updated on writes). DbLive does not check index validity. Next to the migration, add a BeforeDeploy script that drops the index by name if it is invalid; BeforeDeploy runs on every deployment before the migrations, so after a failure the next deployment drops the index and the migration builds it again:
```sql
-- BeforeDeploy/drop-invalid-ix_users_name.sql
do $$
begin
  if exists (select from pg_index where indexrelid = to_regclass('ix_users_name') and not indisvalid) then
    drop index ix_users_name;
  end if;
end $$;
```
Not in the migration file: with a second statement the file is one implicit transaction, `create index concurrently` fails with `25001` and the `drop` is rolled back. Not `drop index concurrently`: in a `do` block it fails with `25001: DROP INDEX CONCURRENTLY cannot be executed from a function`; the plain `drop index` takes a short exclusive lock on the table. By name only: an index that another session is building concurrently is invalid too. The script is idempotent (BeforeDeploy rule 6); remove it once every database has the index. A breaking script that drops an index online/concurrently needs its own `<v>.breaking.settings.json` `{ "TransactionWrapLevel": "None" }`; the migration's settings file does not apply to it.

Batch large updates, in their own version (not the copy of a renamed or moved column: it stays in the migration of its trigger, Section 18.5) with `TransactionWrapLevel: None`, re-runnable (each batch picks the rows not done yet), with a migration test (Section 8.6), which runs such a migration as production does. SQL Server: a `while` loop of `update top (n) ...`; each statement commits on its own. PostgreSQL: a file with several statements is one implicit transaction (Section 16), so the batches must commit themselves: a `do` block with `commit` after each batch (or `call` of a procedure that does it), alone in its file:
```sql
do $$
declare
  batch_size int := 10000;
  from_id int := (select min(user_id) from users);
  to_id int;
  n int;
begin
  loop
    -- the last user of the batch
    select max(user_id), count(*) into to_id, n
    from ( 
      select user_id 
      from users 
      where user_id >= from_id 
      order by user_id 
      limit batch_size
    ) b;

    update users 
    set active = true
    where user_id between from_id and to_id
      and active is null;

    commit;

    exit when n < batch_size;
    from_id := to_id; -- this user is done, the next batch only starts from it
  end loop;
end $$;
```
Go through the key in ranges, with the condition on the updated table itself. Not `where user_id in (select user_id from users where active is null limit 10000)`: when the batch waits for a row that the application is changing, PostgreSQL then checks only `user_id in (...)` again, which is still true, and the batch overwrites the new value without an error. It also searches the table from the start for every batch. The loop does not fill a row that the running application inserts with `null` during the last batch or later: give the column a default, or a trigger, in an earlier version.

### 18.9 Someone edited an applied migration
Preferred: revert the file to its applied content (git history) and add a new version with the intended change. If the edit is cosmetic and the database already matches: deploy once with `RepairMigrationChecksums = true`.
