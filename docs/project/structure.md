# Project Structure

All scripts live under the `Scripts` folder of the SQL project (the `.csproj` names the folder, so it can have another name, see [Embedding the scripts](index.md#embedding-the-scripts)). The names of the folders inside it can be changed in [`settings.json`](configuration.md); the defaults are shown here.

```
Scripts/
  settings.json                        optional project settings
  Migrations/                          optional
    20260808104925.create-users.sql
    20260812090000.split-phones.sql
    20260812090000.breaking.sql
    20260812090000.setup.test.sql
    20260812090000.phones-moved.test.sql
    20260815120000.indexes.sql
    20260815120000.indexes.settings.json
  Code/                                optional
    schemas/sales.sql
    dbo/GetUser.sql
    dbo/GetUser.test.sql
    dbo/GetUser.breaking.sql
  Tests/                               optional
    Orders/setup.test.sql
    Orders/select-orders.test.sql
  BeforeDeploy/                        optional
  AfterDeploy/                         optional
```

## Folders

| Folder | Required | Picked up | Runs |
|--------|----------|-----------|------|
| `Migrations` | no | `*.sql` (except tests) and `*.json`, including subfolders | Once per database, in version order |
| `Migrations` (tests) | no | `<version>.<name>.test.sql` and `<version>.setup.test.sql`, including subfolders | From xUnit, each in a new database; never in a deployment |
| `Code` | no | `*.sql` (except tests, breaking scripts and `setup.test.sql`), including subfolders | When the file is new or changed |
| `Code` (breaking scripts) | no | `breaking.sql`, `*.breaking.sql`, including subfolders, sorted by relative path | On **every** breaking deployment, before the breaking scripts of migrations |
| `Tests` | no | every `*.sql` except `setup.test.sql`, including subfolders | From xUnit, or with `RunAllTestsAsync()` |
| `BeforeDeploy` | no | `*.sql`, including subfolders, sorted by relative path | On **every** deployment, before migrations |
| `AfterDeploy` | no | `*.sql`, including subfolders, sorted by relative path | On **every** deployment, after breaking changes |

Every folder is optional; a missing folder is skipped. A project without `Migrations` deploys only code and the BeforeDeploy/AfterDeploy scripts; its tests run as usual.

Nothing else may be in `Scripts`. A file outside these folders, other than `settings.json` in the root, stops the deployment with `FilesOutsideProjectFoldersException` before any of your scripts runs, because DbLive would never read it: a `PostDeployment` folder would never run, and a misspelled `setting.json` would leave every setting at its default. Keep other scripts and documents outside `Scripts`. Hidden files and folders, whose names start with a dot (`.DS_Store`, `.gitkeep`), do not count as outside; inside the project folders they are read like any other file.

Folder and file names are matched ignoring case. "Sorted by relative path" compares the path with `/` character by character, ignoring case, so the order is the same on every OS and machine: `01-users.sql`, `02-roles.sql`, `sub/01.sql`. Number the files to control the order.

Files with other extensions (`.txt`, `.md`) inside these folders are ignored, so notes can sit next to scripts. The one exception is a `.json` file with settings that DbLive would not read: it stops the deployment. Only a script of `Migrations` has a [settings file](configuration.md#item-settings), and the settings of the project are in the root.

Two files whose paths differ only by case, such as `Code/dbo/GetUser.sql` and `Code/dbo/getuser.sql`, stop the deployment with `ScriptPathsDifferOnlyByCaseException` before any of your scripts runs, whatever their folder or extension. Such files can exist only on a case-sensitive file system (Linux), and DbLive identifies files ignoring case, so they would be one item. Rename or delete one of them.

On SQL Server, the path of a code file or of a breaking script under `Code`, relative to `Scripts`, can have at most 450 characters, and the path of a `BeforeDeploy` or `AfterDeploy` script at most 444: DbLive keeps the path as a key in its tables, and SQL Server limits a key to 900 bytes. A longer path, possible on Linux or on Windows with long paths enabled, stops the deployment with `ScriptPathTooLongException` before any of your scripts runs. Shorten the folder or file names. PostgreSQL does not limit the paths this way.

!!! warning "Ship applied migrations with every build"
    Once a database has applied migrations, every build you deploy to it must contain them. If they are missing, for example because a migration file was deleted or the deployer was built from an older commit, the deployment fails with `DatabaseAheadOfProjectException` before it changes anything. DbLive does not roll back a database: see [Roll back a release](../deployment/migrations.md#roll-back-a-release).

## File names

One format in every folder: **`[<version>.][<name>.]<type>.sql`**. The type is the last part of the name and a full word:

| Folder | File | Names |
|--------|------|-------|
| `Migrations` | migration | `007.phones.sql`, `007.migration.sql`, `007.phones.migration.sql` |
| | breaking script | `007.breaking.sql`, `007.phones.breaking.sql` |
| | test | `007.phones-moved.test.sql` |
| | test data | `007.setup.test.sql` |
| | settings of a script | the name of the script with `.settings.json` in place of `.sql`: `007.phones.settings.json`, `007.breaking.settings.json` |
| `Code` | object | `GetUser.sql`, `dbo.GetUser.sql` |
| | breaking script | `GetUser.breaking.sql`, `breaking.sql` |
| | test | `GetUser.test.sql`, `AddOrder.rejects-zero.test.sql` |
| | test data | `setup.test.sql` |
| `Tests` | test, test data | any `*.sql`, `setup.test.sql` |
| `BeforeDeploy`, `AfterDeploy` | script | any `*.sql` |
| root | settings | `settings.json` |

Case does not matter: `001.Migration.SQL` is a migration.

A name that DbLive does not recognize stops the deployment with `InvalidScriptNamesException` before any of your scripts runs. DbLive never guesses: a breaking script read as a migration would drop a column while the old application still uses it, and a test read as code would leave its rows in the database. The message lists every wrong name of the project, each with its right name:

```
2 file(s) have a name that DbLive does not recognize. Rename them:
- 'Migrations/007.b.drop-phone.sql': the type is a full word and the last part of the name: '007.drop-phone.breaking.sql'.
- 'Code/GetUser.tests.sql': a test is 'GetUser.test.sql'. If the file creates an object of the database, name it 'GetUser-tests.sql'.
An applied script of the Migrations folder is found by its version and type, so a new name changes nothing in the database.
```

| Wrong name | Right name |
|------------|------------|
| `007.b.drop-phone.sql`, `007.breaking.drop-phone.sql`: the type first | `007.drop-phone.breaking.sql` |
| `007.m.sql`, `007.b.sql`, `Code/GetUser.b.sql`, `Code/GetUser.t.sql`: a short form | `007.migration.sql`, `007.breaking.sql`, `GetUser.breaking.sql`, `GetUser.test.sql` |
| `005.dbo.Users.sql`: a dot in the name of a migration | `005.dbo-Users.sql` |
| `007.phones.up.sql`: a type of another tool | `007.phones-up.sql` |
| `007.settings.json`, `007.m.s.json`: not the name of a script | `007.phones.settings.json` for `007.phones.sql` |
| `Code/breaking.GetUser.sql`, `Code/test.GetUser.sql`: the type first | `GetUser.breaking.sql`, `GetUser.test.sql` |
| `Code/GetUser.tests.sql`, `Code/GetUser.spec.sql`, `Code/setup.sql` | `GetUser.test.sql`, `setup.test.sql` |
| `AfterDeploy/statuses.test.sql`, `Tests/drop-old.breaking.sql`: a type that the folder does not have | in the folder where it belongs, or `statuses-test.sql` |

!!! warning "Two names that DbLive cannot check"
    `Code/get_user_test.sql` can be a function, and `Migrations/008.drop-phone-breaking.sql` a migration, so DbLive reads them as such. A test and a breaking script have their type after a **dot**: `get_user.test.sql`, `008.drop-phone.breaking.sql`.

    A test under such a name stops the deployment [when it runs](../unit-testing/index.md#a-test-under-a-wrong-name). Nothing finds the breaking script: it drops the column with the release.

## Migration files

**Version.** The first part of the name, a whole number of digits only, at most 9223372036854775807 (64-bit). `001`, `1` and `20260808104925` are valid, `+001` and `-5` are not; `001` and `1` are the same version. For teams, use UTC timestamps (`yyyyMMddHHmmss`) so that branches do not collide, and set `"EnforceTimestampVersion": true` to reject anything else.

**Type.** A migration needs no type: `20260808104925.create-users.sql`. Every version must have one migration. A breaking script, the destructive part that runs only in a breaking deployment, ends with `.breaking.sql`; a version has at most one.

There are no undo scripts. An undo file (`005.undo.sql`, `005.phones.undo.sql`, `005.u.sql`, `005.undo.settings.json`) stops the deployment with `UndoNotSupportedException` before any of your scripts runs: delete it. See [Roll back a release](../deployment/migrations.md#roll-back-a-release).

**Name.** Free text without dots, for humans only. The words `migration`, `breaking` and `test` are types and not names.

**Tests.** A `.sql` file whose last part is `test` is a [migration test](../unit-testing/migration-tests.md) and never runs in a deployment: `007.phones-moved.test.sql`, with its data in `007.setup.test.sql`. A name that only looks like one (`007.setup.tests.sql`, `007.phones.old.test.sql`, `007.test.sql`) is an error, so test data never runs as a migration. For a migration use a name without that part: `005.phones-test.sql`.


**Settings.** A migration or breaking script can have a file with its own [settings](configuration.md#item-settings). It has the name of the script: `20260815120000.indexes.settings.json` for `20260815120000.indexes.sql`, `005.breaking.settings.json` for `005.breaking.sql`. A settings file needs its script.

Migrations are matched by version and type, not by path. You can rename an applied migration, or move old ones into a subfolder such as `Migrations/Old/`, at any time. Their rows in `dblive.migration` keep the old `relative_path` and `name`.

## Code files

Any `*.sql` file under `Code` that is not a test and not a breaking script is a code object: a procedure, function, view, trigger or schema. Organise subfolders as you like (by schema, by object type). A file is executed again whenever its content changes, so it must be safe to run repeatedly: `create or alter` on SQL Server, `create or replace` (or `drop ... if exists` followed by `create`) on PostgreSQL. See [Code Deployment](../deployment/code.md).

`breaking.sql` and `*.breaking.sql` under `Code` are breaking scripts: they drop old versions of code objects in the breaking phase, on every breaking deployment, so they must be idempotent (`drop ... if exists`). Keep `GetUser.breaking.sql` next to `GetUser.sql`, or one `breaking.sql` per folder. See [Dropping an old procedure version](../deployment/breaking-changes.md#dropping-an-old-procedure-version).

## Test files

- In `Tests`, every `.sql` file except `setup.test.sql` is a test.
- In `Code`, every `*.test.sql` except `setup.test.sql` is a test. Keep `GetUser.test.sql` next to `GetUser.sql`. Several tests of one object are named `<object>.<case>.test.sql`: `AddOrder.rejects-zero.test.sql`.
- `setup.test.sql` runs before each test in the **same** folder (not in subfolders), in `Tests` and in `Code`. It is not a test and is never deployed as code.
- In `Migrations`, `<version>.<name>.test.sql` is a test of the migration of that version, and `<version>.setup.test.sql` is its data. See [Migration Tests](../unit-testing/migration-tests.md).

See [Unit Testing](../unit-testing/index.md).

## BeforeDeploy and AfterDeploy

These scripts run on every deployment, also when only breaking changes are deployed, so they must be idempotent. The database may still be empty when `BeforeDeploy` runs for the first time. Typical uses: permissions, database options, reference data kept up to date with `merge`.

A database option that needs the database to itself, such as `READ_COMMITTED_SNAPSHOT` on SQL Server, takes `WITH ROLLBACK IMMEDIATE`, which ends the other sessions of the database (see [Item settings](configuration.md#item-settings)). Check the option first, so that the statement runs only when the option changes, not on every deployment:

```sql
-- BeforeDeploy/read-committed-snapshot.sql
if (select is_read_committed_snapshot_on from sys.databases where database_id = db_id()) = 0
    alter database current set read_committed_snapshot on with rollback immediate;
```

A failed script stops the deployment with `FolderDeploymentException`: the message names the file and contains the SQL error, and the inner exception is the `DbLiveSqlException`. The scripts after it do not run.

## File encoding

Save every file of the project as UTF-8, with or without a BOM. UTF-16 and UTF-32 work only with a BOM; SSMS saves UTF-16 with a BOM, so its files work. There is no setting for another encoding.

A file with bytes that are not UTF-8, such as a script saved in Windows-1252 or Windows-1251 by an old editor, stops the deployment with `FileNotUtf8Exception`, which names the file, before any of your scripts runs. Read as UTF-8, each of its non-ASCII characters would become `�` and be deployed so: `N'Résumé'` would be stored as `N'R�sum�'`. A test file fails when the tests are read. Convert the file from the encoding it was written in, for example with "Reopen with Encoding" and then "Save with Encoding" in VS Code, and check its non-ASCII characters.

DbLive 1.x deployed such files without an error. After the upgrade:

- A code file, a BeforeDeploy or AfterDeploy script, a test, a settings file, or a migration that is not applied yet: convert it to UTF-8. A code file then has a new checksum and is deployed again, with the right text.
- A migration or breaking script that is already applied: converting it changes its text (`�` becomes `é`), so the next deployment fails with `MigrationChecksumMismatchException`. Either save it as UTF-8 with the text DbLive 1.x read, which keeps the checksum:

    ```powershell
    pwsh -c '$p = "Scripts/Migrations/001.status.sql"; [IO.File]::WriteAllText($p, [IO.File]::ReadAllText($p))'
    ```

    or convert it properly and deploy once with `RepairMigrationChecksums = true` (see [Checksums](../deployment/migrations.md#checksums)). Either way, the rows the migration wrote hold `�`: fix them with a new migration.

## Line endings

Line endings do not matter. A Windows checkout (CRLF) and a Linux checkout (LF) of the same file have the same [checksum](../deployment/migrations.md#checksums), so developers on Windows and CI on Linux can deploy to the same database without `.gitattributes`. Scripts run with the line endings they have in the file.
