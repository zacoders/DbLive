# DbLive: folders, file names and settings

> One file of the DbLive reference for AI agents. Read https://zacoders.github.io/DbLive/llms.txt first: it has the hard rules ("rule 14") and says when to open which file.
> Sections by file, `https://zacoders.github.io/DbLive/llms/<file>`: `code.md` 6, 7, 18.6; `csharp-api.md` 11.1, 11.2, 11.3, 11.4, 11.5; `database.md` 15, 16; `deployment.md` 10, 12, 18.8; `docker-image.md` 19; `exceptions.md` 17.1; `files-and-settings.md` 4, 9; `migrations.md` 5, 8.6, 18.3, 18.4, 18.7, 18.9; `project.md` 2, 3, 14, 18.1, 18.2, 18.10, 18.11; `rename-column.md` 18.5; `running-tests.md` 8.2; `test-failures.md` 17.2; `test-frameworks.md` 11.6, 13, 18.12; `writing-tests.md` 8.1, 8.3, 8.4, 8.5.

## 4. Scripts folder: discovery rules

Paths below are relative to the scripts root. Folder names are configurable in `settings.json` (Section 9), also as nested paths written with `/` or `\` (both work on any OS).

| Folder (default name) | Required | Files picked up | Search | Order |
|---|---|---|---|---|
| `Migrations` | no | `*.sql`, `*.json`; any subfolder | recursive | by version number |
| `Migrations` (tests) | no | `<version>.<name>.test.sql` and their data, `<version>.setup.test.sql` (Section 8.6) | recursive | the test framework decides; each in a new database, never in a deployment |
| `Code` | no | `*.sql` except tests, breaking scripts and `setup.test.sql` | recursive | groups from `CodeSubFoldersDeploymentOrder` first, then the rest; inside a group the files start by relative path, run in parallel with retries |
| `Code` (breaking scripts) | no | `breaking.sql`, `*.breaking.sql` (Section 6.1) | recursive | by relative path; only in the breaking phase |
| `Tests` | no | every `*.sql` except `setup.test.sql` | each folder, all subfolders | with `RunAllTestsAsync` by relative path, one at a time by default (Section 8.2); with `[SqlFact]` xUnit decides |
| `Code` (tests) | no | `*.test.sql` except `setup.test.sql` | each folder, all subfolders | as `Tests`, after them with `RunAllTestsAsync` |
| `BeforeDeploy` | no | `*.sql` | recursive | by relative path |
| `AfterDeploy` | no | `*.sql` | recursive | by relative path |
| root | no | `settings.json` | root only | — |

A missing folder is skipped. A project without `Migrations` deploys only code and BeforeDeploy/AfterDeploy scripts, and its tests run as usual (Section 8); rule 9 still applies.

Nothing else may be in the scripts root. A file outside the five project folders (the names from `settings.json`, also nested ones such as `db/Code`) that is not `settings.json` in the root fails the deployment with `FilesOutsideProjectFoldersException`: DbLive would never read it, so a `PostDeployment/` folder would never run and a misspelled `setting.json` would leave every setting at its default. The exception gives the number of such files, names the first five by relative path, and lists the project folders. The check runs on every read of the project, like the case check below, so the deployment stops when it loads the project (Section 12, step 1), before it changes anything on the server; `[SqlFact]` discovery and `IDbLiveTester` fail the same way. Hidden files and folders, whose name starts with a dot (`.DS_Store`, `.gitkeep`, `.vs/`), do not count as outside. Inside a project folder they are read like any other file: `Code/.old/x.sql` is deployed, and a macOS `Migrations/._001.migration.sql` fails with `InvalidMigrationVersionException`. There is no setting to allow other folders: keep such files outside the scripts root (for `SetProject`, outside the `Scripts` folder that the DbLive package embeds). `CodeFolder: ""` makes the scripts root the Code folder, so the check never fails; it fits only a project that has nothing but code files (see the next check).

A file in more than one project folder fails the deployment the same way, with `FilesInSeveralProjectFoldersException`: a project folder inside another one (`TestsFolder: "Code/Tests"`; `MigrationsFolder: "db/Migrations"` with `CodeFolder: "db"`), two folder settings that name one folder, or `CodeFolder: ""` next to files in `Migrations/`, `Tests/`, `BeforeDeploy/` or `AfterDeploy/`. DbLive would read such a file more than once: a migration also as code, a migration breaking script also as a breaking script of the Code folder, a test of `Tests/` also as code, outside the rolled-back transaction of a test. The exception gives the number of such files and names the first five by relative path, each with the folder settings it is in (`'Tests/x.sql' (CodeFolder: "", TestsFolder: "Tests")`). It is a check of the files, not of the settings: a project folder inside another one passes while it has no files, so `CodeFolder: ""` works for a project of code files, and hidden files (`Migrations/.gitkeep`) do not count.

Folders, `settings.json` and the parts of a file name, extension included (`001.Migration.SQL`, Section 4.1), are matched ignoring case on every OS and in every culture (`001.BREAKING.sql` is a breaking script also in `tr-TR`). "By relative path" means ordinal, ignoring case (`StringComparer.OrdinalIgnoreCase` on the path with `/`), the same on every OS and in every culture: `a-b/x.sql`, `A.sql`, `a/x.sql`, `a_b.sql`, `b.sql`.

Two files whose relative paths differ only by case (`Code/dbo/GetUser.sql` and `Code/dbo/getuser.sql`, or `Tests/Orders/x.sql` and `Tests/orders/x.sql`; possible only on a case-sensitive file system such as Linux) fail the deployment with `ScriptPathsDifferOnlyByCaseException`, which names both paths. "Only by case" means equal for `StringComparer.OrdinalIgnoreCase` or in lower case (`ToLowerInvariant()`, the stored path, Section 15); the two differ for a few letters, such as the Kelvin sign `K` and `k`, `ẞ` and `ß`, `σ` and `ς`, and either one fails. The check covers every file of the project, whatever its folder or extension (also ignored `.txt`/`.md` files), and runs on every read of the project, so a deployment stops when it loads the project (Section 12, step 1), before it changes anything on the server; `[SqlFact]` discovery and `IDbLiveTester` fail the same way. Reason: DbLive finds files and identifies them in `dblive` ignoring case (Section 15), so such files would be one item. Never create two files whose paths differ only by case; rename or delete one of them.

Path length on SQL Server: the relative path of a code file or a breaking script of the Code folder has at most 450 characters, and of a BeforeDeploy or AfterDeploy file at most 444. The path is the clustered key of `dblive.code` and, after `folder_type`, of `dblive.folder_items` (Section 15), and a clustered key holds at most 900 bytes: two per character of the path. A longer path, possible on Linux or on Windows with long paths enabled, fails the deployment with `ScriptPathTooLongException`, which names the file (`RelativePath`). The check runs when the deployment loads the project (Section 12, step 1), before it changes anything on the server. DbLive 1.5 and older ran such a file and then failed to record it (Msg 1946, `The index entry of length ... exceeds the maximum length of 900 bytes`), in every round of the code deployment. The paths of migrations and tests are not checked: they are not a key. PostgreSQL checks no length: the path is `text`, and a b-tree entry holds about 2700 bytes. Shorten the names of the folders or of the file.

Other files (`.txt`, `.md`, ...) inside the project folders are ignored; a `.txt` in `Migrations` too (the demos keep `002.notes.txt` next to migrations). A `.json` file is an error where it looks like settings that DbLive would not read: in `Migrations` every `.json` file is the settings file of a script (Section 9.3), so another name fails the deployment (`004.custom.json` → `InvalidScriptNamesException`), and so does a `.sql` or `.json` file there whose name does not start with a version number (`config.json`, `readme.sql` → `InvalidMigrationVersionException`); in the other folders `settings.json` and `*.settings.json` → `InvalidScriptNamesException`, but not in a hidden folder (`Code/.vscode/settings.json`), and any other `.json` file is ignored.

Encoding: every file DbLive reads (scripts, item settings files, `settings.json`) is UTF-8, with or without a BOM; UTF-16 and UTF-32 are read only with a BOM (SSMS saves UTF-16 LE with a BOM, which works). The same rule holds for `SetProject` and `SetScriptsFolder`. A file with bytes that are not UTF-8, such as a script saved in Windows-1252 or Windows-1251 without a BOM (the ANSI code page of an old editor), fails with `FileNotUtf8Exception`, which names the file (`RelativePath`) and where it was read from (the folder or the dll). Reason: read as UTF-8, each of its non-ASCII characters would become `U+FFFD` (`�`) and be deployed so, in comments and in string literals alike (`N'Résumé'` → `N'R�sum�'` in the table); DbLive 1.x did that without an error. The files the deployment runs and `settings.json` are read when the project is loaded (Section 12, step 1), so the deployment stops before it changes anything on the server; a test file fails when the tests are read (`[SqlFact]` discovery, `IDbLiveTester`). There is no setting for another encoding and no detection of it: the same file would give another text and another checksum on another machine. Convert the file from the encoding it was written in (`iconv -f WINDOWS-1252 -t UTF-8`, or "Reopen with Encoding" and "Save with Encoding" in VS Code) and check its non-ASCII characters. Two cases are not caught: a UTF-8 BOM followed by bytes of another encoding is read with `U+FFFD`, and UTF-16 without a BOM is read as UTF-8 with `\0` characters when its text is ASCII or Cyrillic. Always write files of a DbLive project in UTF-8.

A file that is not UTF-8 and that DbLive 1.x deployed:
- A file that is not an applied migration: convert it. A code file then runs again, with the right text.
- An applied migration or breaking script: converting it changes its text, so the next deployment fails with `MigrationChecksumMismatchException` (Section 5.4). Either keep the text that DbLive 1.x read: `pwsh -c '$p = "Scripts/Migrations/001.status.sql"; [IO.File]::WriteAllText($p, [IO.File]::ReadAllText($p))'` (PowerShell 7). Or convert it and deploy once with `RepairMigrationChecksums = true`. The rows it wrote hold `�` in both cases: fix them with a new migration.

`setup.test.sql` is the test setup file of its folder (Section 8.1), in `Tests/` and in `Code/`. It is never a test and never deployed as code. In `Migrations/` the setup file belongs to a version, not to a folder: `007.setup.test.sql` (Section 8.6). The name is fixed: an `init.sql` (the old name) is a test in `Tests/` and a code object in `Code/`.

### 4.1 File names

One format in every folder: **`[<version>.][<name>.]<type>.sql`**. The type is the last part of the name and a full word. These are all names that DbLive reads:

| Folder | File | Names |
|---|---|---|
| `Migrations/` | migration | `007.phones.sql`, `007.migration.sql`, `007.phones.migration.sql` |
| | breaking script | `007.breaking.sql`, `007.phones.breaking.sql` |
| | test (Section 8.6) | `007.phones-moved.test.sql` |
| | test data | `007.setup.test.sql` |
| | settings of a script (Section 9.3) | the name of the script with `.settings.json` in place of `.sql`: `007.phones.settings.json`, `007.breaking.settings.json` |
| `Code/` | object | `GetUser.sql`, `dbo.GetUser.sql` |
| | breaking script (Section 6.1) | `GetUser.breaking.sql`, `breaking.sql` |
| | test | `GetUser.test.sql`, `AddOrder.rejects-zero.test.sql` |
| | test data | `setup.test.sql` |
| `Tests/` | test, test data | any `*.sql`, `setup.test.sql` |
| `BeforeDeploy/`, `AfterDeploy/` | script | any `*.sql` |
| root | settings | `settings.json` |

- **A name of `Migrations/` has no dots**: `005.dbo-Users.sql`, not `005.dbo.Users.sql`. In `Code/` a name may have them, `<schema>.<object>.sql` and `<object>.<case>.test.sql` for several tests of one object (the name of the case is a convention, DbLive does not check it).
- **A name that DbLive does not recognize is an error, never a file of another type**: `InvalidScriptNamesException`. Its message lists every wrong name of the project, in all folders, each with its right name (`RelativePaths`: all of them). So one round of renames fixes a project. The names are checked on every read of the project, so the deployment stops when it loads the project (Section 12, step 1), before it changes anything on the server; `[SqlFact]` discovery and `RunAllTestsAsync` fail the same way. A test read as code would leave its rows in the database, and a breaking script read as a migration would drop a column that the running application uses.
- **Two names are not caught**, because they can be a function or a migration too. `Code/get_user_test.sql` is a code object: DbLive runs the test as code, and its assert stops the deployment (`The script is a SQL test: ...`, Section 8.1). `Migrations/008.drop-phone-breaking.sql` is a migration, so it drops the column with the release: nothing finds that.
- The names cannot be changed: there is no setting for them. The key `TestFilePatterns` of DbLive 2 → `InvalidProjectSettingsException` (Section 9.1).

| Wrong name | Why | Right name |
|---|---|---|
| `007.b.drop-phone.sql`, `007.breaking.drop-phone.sql` | the type first | `007.drop-phone.breaking.sql` |
| `007.m.orders.sql`, `007.migration.orders.sql` | the type first | `007.orders.sql` |
| `007.m.sql`, `007.b.sql` | a short form | `007.migration.sql`, `007.breaking.sql` |
| `007.m.s.json`, `007.b.settings.json`, `007.settings.json`, and `007.migration.settings.json` next to `007.phones.sql` | not the name of a script | the name of its script: `007.phones.settings.json`, `007.breaking.settings.json` |
| `005.dbo.Users.sql` | a dot in the name | `005.dbo-Users.sql` |
| `007.phones.braking.sql`, `007.phones.up.sql` | an unknown type | the message lists the types; for a migration `007.phones-up.sql` |
| `007.phones.down.sql` | an undo script of another tool | delete it (Section 18.8) |
| `007.setup.tests.sql`, `007.phones.setup.test.sql` | test data, one file for each version | `007.setup.test.sql` |
| `007.phones.old.test.sql`, `007.phones.tests.sql` | a test | `007.phones-old.test.sql`, `007.phones.test.sql` |
| `005.test.sql`, `005.b.test.sql` | a test without a name | `005.<name>.test.sql`; the message has the name for a script too |
| `007.sql` | neither a name nor a type | `007.migration.sql` |
| `Code/GetUser.b.sql`, `b.sql`, `breaking.GetUser.sql` | a short form, the type first | `GetUser.breaking.sql`, `breaking.sql` |
| `Code/GetUser.t.sql`, `t.GetUser.sql`, `test.GetUser.sql`, `GetUser.tests.sql`, `GetUser.spec.sql` | a test under another name | `GetUser.test.sql`; for an object of a schema `test`: `test-GetUser.sql` |
| `Code/setup.sql`, `GetUser.setup.sql`, `setup.tests.sql` | test data under another name | `setup.test.sql`; for an object: `GetUser-setup.sql` |
| `Code/GetUser.undo.sql`, `GetUser.migration.sql` | a type that `Code/` does not have | delete it, or move it to `Migrations/` |
| `.breaking.sql` in `Tests/`, `BeforeDeploy/`, `AfterDeploy/`; `.test.sql` in `BeforeDeploy/`, `AfterDeploy/`; `settings.json`, `*.settings.json` in every folder but `Migrations/` | a type that the folder does not have | the folder where the file belongs, or `statuses-test.sql` |

In `Code/` a name cannot start with `breaking`, `test`, `tests` or `t` (as a part of its own: `breaking-news.sql` is a code object), and cannot end with `b`, `t`, `tests`, `spec`, `setup`, `undo` or `migration`; none of these words is a whole name, except `breaking.sql`. Every other part is a part of the name: `b.GetUser.sql` is a code object, `b` can be a schema. The message warns when another file has the right name already: do not overwrite it.

## 9. `settings.json`

### 9.1 Format

- Location: `Scripts/settings.json`. Optional; a missing or empty file means defaults.
- JSON with `//` and `/* */` comments allowed.
- **Property names are case-sensitive PascalCase** (`TransactionWrapLevel`, not `transactionWrapLevel`).
- **Unknown properties are errors** (`InvalidProjectSettingsException: Invalid project settings file settings.json: The JSON property 'X' could not be mapped...`). `TestFilePatterns` of DbLive 2 has an error of its own: the names of the tests are fixed (Section 4.1). First rename every file of `Code/` that matches its patterns to `<name>.test.sql`, then delete the key: a test under another name runs as code, and its assert stops the deployment (Section 8.1).
- **Trailing commas are errors.**
- An error in the file (an unknown or wrongly cased key, a wrong value, `null`, a `ProjectId` longer than 128 characters, invalid JSON) fails the deployment, `RunAllTestsAsync` and the discovery of `[SqlFact]` tests with `InvalidProjectSettingsException`, before anything runs. The message is `Invalid project settings file <path>: ` and the error, which names the key or the position: the error of `System.Text.Json`, or for `null` (but of a number or `true`/`false` key), for an enum, for a time span and for the length of `ProjectId` the error of DbLive (`The value of 'CodeFolder' cannot be null. Path: $.CodeFolder.`, `An item of 'CodeSubFoldersDeploymentOrder' cannot be null. Path: $.CodeSubFoldersDeploymentOrder[1].`, `The value of 'TransactionWrapLevel' must be "Deployment", "Migration" or "None". Path: $.TransactionWrapLevel.`, `The value of 'CodeItemTimeout' must be a time span "hh:mm:ss" or "d.hh:mm:ss", such as "00:00:30" or "1.00:00:00". Path: $.CodeItemTimeout.`, `The value of 'ProjectId' cannot be longer than 128 characters. Path: $.ProjectId.`). `RelativePath` is the file, the inner exception the `JsonException`. DbLive 1.5 threw the `JsonException` itself, without the file, also for an empty file.
- An enum value is the name of the value as a string, in any case (`"None"`, `"none"`). **Every other form is an error**: a number (`2`, also of a value that exists), a number in a string (`"2"`), names joined by a comma (`"Migration, None"`), a name with a space around it. DbLive 1.5 took a number and a number in a string and did not check that the enum has the value: `"TransactionWrapLevel": 3` ran every migration without a transaction. Write the name instead of the number: `TransactionWrapLevel` 0 is `Deployment`, 1 `Migration`, 2 `None`; `TransactionIsolationLevel` and `TestsTransactionIsolationLevel` 0 are `ReadCommitted`, 1 `RepeatableRead`, 2 `Serializable`, 3 `Snapshot`; `MigrationChecksumMode` 0 is `Strict`, 1 `Warn`.
- `TimeSpan` format: a string `"hh:mm:ss"` or `"d.hh:mm:ss"`, with an optional fraction of a second (for example `"00:00:30"`, `"01:00:00"`, `"1.00:00:00"`, `"00:00:00.5"`). `"00:00:00"` is no limit. **Every other form is an error**: a plain number (`"60"`; write 30 seconds as `"00:00:30"`, 60 days as `"60.00:00:00"`), `"hh:mm"` (`"02:00"`; write `"02:00:00"`), `"d.hh:mm"`, a JSON number without quotes (`60`), hours above 23 (`"24:00:00"`; write `"1.00:00:00"`), and a negative value (`"-00:00:30"`: `The value of '<key>' cannot be negative.`). DbLive 1.5 read time spans with the converter of the .NET runtime: on .NET 9 and later `"60"` was 60 days and `"02:00"` 2 hours, on .NET 8 both were errors.
- List values replace the defaults; they are not merged. An empty list is `[]`.
- `null` is an error for every key, also for `ProjectId` (no ID is a missing key), for an item of a list and for the whole file. Leave a key out to keep its default. DbLive 1.5 read `"ProjectId": null` as no ID.

### 9.2 All keys

| Key | Type | Default | Effect |
|---|---|---|---|
| `ProjectId` | string (max 128) | not set | Binds the project to the database (Section 14). Not set: every deployment logs a warning. |
| `TransactionWrapLevel` | `Deployment` \| `Migration` \| `None` | `Migration` | Transaction scope (Section 10). Default for every migration and breaking script. |
| `TransactionIsolationLevel` | `ReadCommitted` \| `RepeatableRead` \| `Serializable` \| `Snapshot` | `ReadCommitted` | Isolation for deployment transactions and for every deployment command (a code file in its own transaction and a command without a transaction, such as a BeforeDeploy/AfterDeploy script, get it on their connection); default for every migration and breaking script. `Snapshot` is SQL Server only and needs `ALLOW_SNAPSHOT_ISOLATION ON`. SQL Server does not allow `ALTER TABLE` and index DDL (`CREATE`, `ALTER`, `DROP INDEX`) in a snapshot transaction (Msg 3964), so `Snapshot` here fails every migration and breaking script in a transaction that alters a table or an index, and a code file with index DDL; set it in the item settings of a data migration instead (Section 9.3). On SQL Server `Snapshot` here logs a warning that says so, on every deployment and before `RunAllTestsAsync`. |
| `TestsTransactionIsolationLevel` | same | `Serializable` | Isolation of test transactions. |
| `MigrationsFolder` | string | `Migrations` | Folder path relative to the scripts root (same for the other `*Folder` settings). |
| `CodeFolder` | string | `Code` | |
| `TestsFolder` | string | `Tests` | |
| `BeforeDeployFolder` | string | `BeforeDeploy` | |
| `AfterDeployFolder` | string | `AfterDeploy` | |
| `CodeSubFoldersDeploymentOrder` | string[] | `[]` | Code subfolders deployed first, in this order. |
| `EnforceTimestampVersion` | bool | `false` | Require `yyyyMMddHHmmss` migration versions. |
| `MigrationChecksumMode` | `Strict` \| `Warn` | `Strict` | Reaction to edited applied migrations. |
| `NumberOfThreadsForCodeDeploy` | int | `10` | Parallel code deployment. |
| `NumberOfThreadsForTestsRun` | int | `1` | Tests that `IDbLiveTester.RunAllTestsAsync()` runs at a time, also in `[SqlDeployFact]`. More than 1: in parallel, but tests that change database objects run alone, and a test that fails runs once more, alone (Section 8.2). |
| `DeploymentTimeout` | TimeSpan | `1.00:00:00` | Transaction timeout with `TransactionWrapLevel: Deployment`. |
| `MigrationTimeout` | TimeSpan | `12:00:00` | Default `Timeout` of every migration and breaking script: the timeout of the script and of its transaction. |
| `CodeItemTimeout` | TimeSpan | `00:00:30` | Timeout of each code file and each breaking script of the Code folder. |
| `UnitTestItemTimeout` | TimeSpan | `00:01:00` | Timeout of the test file and of `setup.test.sql`, each; the transaction of the test gets twice this value. |
| `BeforeDeployFolderTimeout` | TimeSpan | `06:00:00` | Timeout of each BeforeDeploy file. |
| `AfterDeployFolderTimeout` | TimeSpan | `06:00:00` | Timeout of each AfterDeploy file. |

The timeout of a script is the timeout of the whole file, on SQL Server of all its `GO` batches together; `00:00:00` is no limit (Section 10).

Folder settings and `CodeSubFoldersDeploymentOrder` entries are relative paths. Nested paths may use `/` or `\` on any OS: `"db/Code"` and `"db\\Code"` are the same folder. Leading and trailing separators are ignored. A folder setting must not name a folder inside another project folder, or the folder of another setting: as soon as such a folder has a file, the deployment fails with `FilesInSeveralProjectFoldersException` (Section 4). `CodeFolder: ""` is the scripts root, so it fits only a project of code files.

Example:

```json
{
  // Binds this project to a database; max 128 characters.
  "ProjectId": "billing",
  "TransactionWrapLevel": "Migration",
  "TransactionIsolationLevel": "ReadCommitted",
  "EnforceTimestampVersion": true,
  "MigrationChecksumMode": "Strict",
  "CodeSubFoldersDeploymentOrder": [ "schemas", "types" ]
}
```

### 9.3 Item settings (`<name of the script>.settings.json`)

One optional settings file per script, with the name of the script and `.settings.json` in place of `.sql`: `004.migration.settings.json` for `004.migration.sql`, `007.phones.settings.json` for `007.phones.sql`, `007.breaking.settings.json` for `007.breaking.sql`. The whole name counts, leading zeros included, ignoring case; the two files may be in different subfolders. Any other name → `InvalidScriptNamesException`, whose message has the right one (Section 4.1). A settings file applies to its own script only and requires that script to exist (Section 5.1).

Same JSON rules as `settings.json` (Section 9.1). Allowed keys only:

| Key | Values | Effect for this script | Default when the key is missing |
|---|---|---|---|
| `TransactionWrapLevel` | `Migration` \| `None` | `Migration`: the script runs in its own transaction. `None`: no transaction. Needed for the statements that cannot run in a transaction: `ALTER DATABASE` and full-text DDL on SQL Server (an `ALTER DATABASE` option that needs the database to itself also takes `WITH ROLLBACK IMMEDIATE`, Section 16), `CREATE/DROP INDEX CONCURRENTLY` and `VACUUM` on PostgreSQL (keep such a statement alone in its file, Section 16). And for index builds, online or not, and a backfill in batches: without a transaction each statement releases its locks when it ends, in a transaction they are held to its commit (Section 18.7). `Deployment` is an error (`InvalidMigrationItemSettingsException`). | project `TransactionWrapLevel` |
| `TransactionIsolationLevel` | `ReadCommitted` \| `RepeatableRead` \| `Serializable` \| `Snapshot` | Isolation of the script's transaction and of its SQL command. Without a transaction (`None`) it is set on the connection: `SET TRANSACTION ISOLATION LEVEL` on SQL Server, `SET SESSION CHARACTERISTICS AS TRANSACTION ISOLATION LEVEL` on PostgreSQL (the level of the implicit transaction of the command). `Snapshot` (SQL Server) fits a script that reads and changes data: `ALTER TABLE` and index DDL fail in a snapshot transaction (Msg 3964); without a transaction (`None`) they run. On PostgreSQL the level of a script in a transaction of DbLive (a migration with `Migration`, a code file, `setup.test.sql`, a test) comes from the settings (this key, `TransactionIsolationLevel` or `TestsTransactionIsolationLevel` of `settings.json`), not from the script: DbLive reads the ID of the transaction before the script (Section 10), and `set transaction isolation level ...` in the script fails with `25001: SET TRANSACTION ISOLATION LEVEL must be called before any query`, as do `SET TRANSACTION [NOT] DEFERRABLE` and `SET TRANSACTION SNAPSHOT` (verified on PostgreSQL 18). | project `TransactionIsolationLevel` |
| `Timeout` | TimeSpan (format: Section 9.1; `"02:00"` and `"60"` are errors) | Timeout of the script's transaction **and** of the script itself (all its `GO` batches together, Section 10). | project `MigrationTimeout` |

- A missing key falls back to the **project** settings, never to another item's file: `004.migration.settings.json` does not affect `004.breaking.sql`.
- `null` is an error for every key (`InvalidMigrationItemSettingsException: ... The value of 'Timeout' cannot be null. Path: $.Timeout.`): leave the key out for the project value.
- The old key `MigrationTimeout` is an unknown key → `InvalidMigrationItemSettingsException`. Rename it to `Timeout`.
- A `TransactionIsolationLevel` the provider does not support (`Snapshot` on PostgreSQL) fails the deployment when the project is loaded, before anything runs (Section 12, step 1): `NotSupportedTransactionIsolationLevelException`, whose message names the settings file.
- Project `TransactionWrapLevel: Deployment` + item `None`: a warning is logged, and the script runs inside the deployment transaction. With `Deployment` every script runs at the isolation level and under the `DeploymentTimeout` of the deployment transaction: an item's `TransactionIsolationLevel` is only validated, and its `Timeout` is only the timeout of the script.
- `None` is the author's guarantee that the database keeps working if the script stops midway. A failed script reruns from the start on the next deployment, so it must be re-runnable (`if not exists`, `drop ... if exists`).
- Settings files are read from the project on every deployment; the database stores only their hash.

```json
// 20260815120000.migration.settings.json: online index build, no long transaction
{
  "TransactionWrapLevel": "None",
  "Timeout": "01:00:00"
}
```
