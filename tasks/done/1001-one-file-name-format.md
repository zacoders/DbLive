---
type: feature
priority: medium
created: 2026-12-27
closed: 2026-12-27
breaking: true
---
# One strict format of file names for migrations and code

## Release note
**File names have one strict format in every folder: `[<version>.][<name>.]<type>.sql`, the type last and a full word. Any other name is an error, and the setting `TestFilePatterns` is removed.** Before, DbLive read a name that it did not recognize as something else, without a message. `008.drop-phone.breaking.sql` was a migration, so it dropped the column with the release, while the previous application still used it. `Code/GetUser.tests.sql` was deployed as code, and the rows of the test stayed in the database.

All names: https://zacoders.github.io/DbLive/project/structure/#file-names

To upgrade, build and run the tests, or deploy to a test database. Nothing runs before the errors are fixed, and a project whose names are right already has nothing to do.

1. `settings.json` has `TestFilePatterns`: **first** rename every file of `Code` that matches its patterns to `<name>.test.sql`, then delete the key. A test left under another name runs as code and stops the deployment.
2. `InvalidScriptNamesException` lists all wrong names of the project at once, each with its right name. Rename the files as it says. The usual ones:

   | Until now | Now |
   |---|---|
   | `007.b.sql`, `007.b.drop-phone.sql`, `007.breaking.drop-phone.sql` | `007.breaking.sql`, `007.drop-phone.breaking.sql` |
   | `003.m.sql`, `003.m.orders.sql`, `003.migration.orders.sql` | `003.migration.sql`, `003.orders.sql` |
   | `005.dbo.Users.sql` | `005.dbo-Users.sql` |
   | `007.m.s.json`, or `007.migration.settings.json` for the script `007.phones.sql` | the name of the script: `007.phones.settings.json` |
   | `Code/GetUser.b.sql`, `Code/b.sql` | `Code/GetUser.breaking.sql`, `Code/breaking.sql` |
   | `Code/GetUser.t.sql`, `Code/t.GetUser.sql`, `Code/test.GetUser.sql` | `Code/GetUser.test.sql` |

3. A migration named `005.phones.breaking.sql` is a breaking script now, and one named `005.phones.undo.sql` is an undo script. `MigrationItemMustExistsException` and `UndoNotSupportedException` give the new names, `005.phones-breaking.sql` and `005.phones-undo.sql`, one version at a time.

A renamed migration or breaking script does not run again: DbLive finds it by its version and type. A renamed code object runs once more.

In C#, `BreakingScriptMatchesTestPatternException`, `ObsoleteMigrationSettingsFileException` and `UnknownMigrationSettingsException` are removed: `InvalidScriptNamesException` is thrown in their place.

## Problem
Found while working on 0099-16.

A name that DbLive does not recognize is not an error: in `Migrations/` the file is a migration, in `Code/` a code object. So a wrong name of a breaking script, a test or test data runs in production, without a message. The main user of DbLive is an AI agent, which guesses names from other tools and from the files next to it. A loud error with the right name costs an agent one rename, a file that is read as something else costs data.

What makes a wrong name likely:
- **Two orders.** In `Migrations/` the type comes first, `007.breaking.drop-phone.sql`, in `Code/` last, `GetUser.breaking.sql`. After 0099-16 both stand in one folder: `007.b.drop-phone.sql` and `007.phones.test.sql`.
- **Many forms of one name.** A migration has six, a breaking script four in each folder, item settings eight, sixteen with a name.
- **The names of the tests are a setting**, `TestFilePatterns`. With `["*.spec.sql"]` the usual name `GetUser.test.sql` is a code object (verified).

Read as something else today, without an error (verified with a unit test of `DbLiveProject`, on the code without 0099-16):

| File | Meant as | DbLive reads it as |
|---|---|---|
| `Migrations/008.drop-phone.breaking.sql`, `008.drop-phone.b.sql`, `008.drop-phone.braking.sql` | breaking script | migration, when it is the only script of version 8 |
| `Migrations/008.phones.undo.sql`, `008.phones.down.sql` | undo script | migration, the same way |
| `Migrations/008.setup.tests.sql`, `008.migration.setup.test.sql` | test data | migration, the same way |
| `Migrations/008.breaking.phone-dropped.test.sql`, `008.breaking.setup.test.sql` | test, test data | breaking script |
| `Code/breaking.GetUser.sql` | breaking script | code object |
| `Code/GetUser.tests.sql`, `GetUser.spec.sql`, `setup.sql`, `setup.tests.sql` | test, test data | code object |
| `Code/t.GetUser.sql`, `test.GetUser.sql`, `dbo.t.sql` | object, `t` or `test` is a schema or an object | test |
| `Code/dbo.b.sql` | object | breaking script |
| `Code/GetUser.settings.json`, `AfterDeploy/statuses.settings.json` | settings of the script | ignored |
| `AfterDeploy/drop-old.breaking.sql`, `AfterDeploy/statuses.test.sql` | breaking script, test | AfterDeploy script, runs on every deployment |

What it costs:
- A breaking script read as a migration or as code drops the column or the procedure with the release, while the previous application still runs: the one thing the breaking phase is there to prevent. The deployment test does not find it, because a new database has no old application and no data.
- A test read as code is deployed, and the rows it inserts stay in the database (verified on SQL Server 2025 and PostgreSQL 19 with `Code/get_user_test.sql`).

## Where
- `src/DbLive/Project/MigrationFileNameParser.cs`: the names of `Migrations/`, also used by `SelfDeployer/InternalDbLiveProject.cs` for the scripts of DbLive itself (`01.migrations.sql`, valid in the new format)
- `src/DbLive/Project/DbLiveProject.cs`: `CodeBreakingFilePatterns`, `TestSetupFileName`, `GetCodeGroupsAsync`, `GetTestsAsync`, `ReadFiles` (the checks on every read of the project)
- `src/DbLive/Common/Settings/DbLiveSettings.cs`: `TestFilePatterns`; `SettingsTools.cs`: the error of an unknown key
- `src/DbLive/Project/Exceptions/`, `src/DbLive/IDbLive.cs`, `src/DbLive/PublicAPI.Shipped.txt`: the exceptions
- The names of the migration tests, in the code of 0099-16

## The format
Decided by the maintainer, 2026-12-27, for 3.0.0: **`[<version>.][<name>.]<type>.sql`. The type is the last part in every folder, only full words, and what is not recognized is an error.**

| Folder | File | Names |
|---|---|---|
| `Migrations/` | migration | `007.phones.sql`, `007.migration.sql`, `007.phones.migration.sql` |
| | breaking script | `007.breaking.sql`, `007.phones.breaking.sql` |
| | test (0099-16) | `007.phones-moved.test.sql` |
| | test data (0099-16) | `007.setup.test.sql` |
| | settings of a script | the name of the script with `.settings.json` in place of `.sql`: `007.phones.settings.json`, `007.breaking.settings.json` |
| `Code/` | object | `GetUser.sql`, `dbo.GetUser.sql` |
| | breaking script | `GetUser.breaking.sql`, `breaking.sql` |
| | test | `GetUser.test.sql` |
| | test data | `setup.test.sql` |
| `Tests/` | test, test data | any `*.sql`, `setup.test.sql` |
| `BeforeDeploy/`, `AfterDeploy/` | script | any `*.sql` |
| root | settings | `settings.json` |

Case does not matter, as today.

**Several tests of one object**: `<object>.<case>.test.sql`, for example `AddOrder.rejects_zero_quantity.test.sql` next to `AddOrder.sql` and `AddOrder.test.sql` (maintainer, 2026-12-27). It is the name for the docs and the demos, not a rule that DbLive checks: in `Code/` a name may have dots, only the last part is the type. The dot shows where the name of the object ends, `change_quantity.rejects_zero.test.sql`, and keeps the files of an object together. In `Migrations/` a name has no dots: `007.phones-moved.test.sql`.

### What becomes an error
| File | Why | The name in the message |
|---|---|---|
| `007.b.drop-phone.sql`, `007.breaking.drop-phone.sql` | the type first | `007.drop-phone.breaking.sql` |
| `007.m.orders.sql`, `007.migration.orders.sql` | the type first | `007.orders.sql` |
| `007.m.sql`, `007.b.sql` | a short form | `007.migration.sql`, `007.breaking.sql` |
| `007.m.s.json`, `007.b.settings.json`, and `007.migration.settings.json` next to `007.phones.sql` | not the name of a script | the name of its script: `007.phones.settings.json` |
| `005.dbo.Users.sql` | a dot in the name of a migration | `005.dbo-Users.sql` |
| `007.phones.braking.sql`, `007.phones.up.sql`, `007.setup.tests.sql` | an unknown type | the known types, and `007.phones-braking.sql` for a migration |
| `007.phones.setup.test.sql` | a dot in the name; one setup per version (0099-16) | `007.setup.test.sql` |
| `005.test.sql`, `005.t.sql` | a type without a name, a short form | `005.<name>.test.sql`, or another name for a migration |
| `007.sql` | neither a name nor a type: its settings file would be the old `007.settings.json` | `007.migration.sql` |
| `Code/GetUser.b.sql`, `b.sql`, `breaking.GetUser.sql` | a short form, the type first | `GetUser.breaking.sql`, `breaking.sql` |
| `Code/GetUser.t.sql`, `t.GetUser.sql`, `test.GetUser.sql` | a short form, the type first | `GetUser.test.sql`; for an object of a schema `test`: `test-GetUser.sql` |
| `Code/GetUser.tests.sql`, `GetUser.spec.sql`, `setup.sql`, `GetUser.setup.sql` | a test or test data under another name | `GetUser.test.sql`, `setup.test.sql` |
| `Code/GetUser.undo.sql`, `GetUser.migration.sql` | a type that `Code/` does not have | none |
| `.breaking.sql` in `Tests/`, `BeforeDeploy/`, `AfterDeploy/`; `.test.sql` in `BeforeDeploy/`, `AfterDeploy/`; `.settings.json` outside `Migrations/`, except the one in the root | a type that the folder does not have | the folder where it belongs |

- **`Code/` cannot forbid every unknown part**: `<schema>.<object>.sql` is the usual name there. So it has a list: the first part `breaking`, `test`, `tests` or `t`; the last part `b`, `t`, `tests`, `spec`, `setup`, `undo` or `migration`; and the same words as the whole name, but for `breaking.sql`. `b.GetUser.sql` stays a code object, `b` can be a schema.
- **The short forms must be on that list, not only gone.** Otherwise an upgrade turns `GetUser.b.sql` into a code object and drops the old procedure with the release, and a test `t.GetUser.sql` is deployed.
- **`TestFilePatterns` is removed.** The error of the key says both steps: rename the tests to `<name>.test.sql`, then delete the key. Whoever only deletes the key deploys the tests of a project with patterns such as `*_test.sql` as code.
- **One error lists every wrong name of the project**, each with its new name, so an upgrade is one round of renames and not one run per file. It is checked with the other checks of the files on every read of the project, before anything runs.
- **Nothing changes in the database**: an applied item is found by version and type, not by its file name (§5.2), and its checksum is of the content. A code object keeps its name, unless it is on the list above; a renamed one runs once more.

### What stays silent
Seven of the 66 names of the experiment (Notes), accepted:
- `Migrations/008.drop-phone-breaking.sql` and `008.setup.sql`, only when they are the only script of their version: good names of a migration too.
- `Code/b.GetUser.sql` and `Code/GetUser-breaking.sql`.
- `Code/get_user_test.sql`, `test_get_user.sql`, `GetUserTests.sql`: a likely mistake in PostgreSQL projects, but `get_blood_test.sql` can be a real function, so the name cannot decide. 1002 finds them by what they return.

## Questions
- [x] The format? The strict one above, not the first proposal of this task, which kept the old order valid (maintainer, 2026-12-27).
- [x] In 3.0.0, with the names of 0099-16? Yes (maintainer, 2026-12-27). Later it needs 4.0.0, and users would rename files twice.
- [x] `TestFilePatterns`? Removed (maintainer, 2026-12-27). It changes the decision of the same day in 0099-16, that the tests in `Migrations/` follow the patterns.
- [x] `Code/breaking.<name>.sql`? An error. `Code/b.<name>.sql` stays a code object.
- [x] The settings file? The name of its script. One rule, no second way.

## Plan
- [x] One parser for the names of all folders: the folder and the file name in, the kind of the file or an error with the new name out
- [x] One exception with all wrong names. It replaces `BreakingScriptMatchesTestPatternException` (a file has one type now), `ObsoleteMigrationSettingsFileException` and `UnknownMigrationSettingsException`; `UndoNotSupportedException` stays, its message says what to do instead of an undo script, and covers `007.phones.undo.sql` too
- [x] `TestFilePatterns` removed, with its own error
- [x] The migration tests of 0099-16 by the fixed names (done in 0099-16)
- [x] In `DemoMSSQL` `003.m.orders.sql` → `003.orders.sql`; in `Demo.PostgreSQL.Chinook` `20260208142812.migration.settings.json` → `20260208142812.indexes.settings.json`; `TestFilePatterns` out of `settings.json` of `DemoMSSQL` and `AdventureWorks`. The template needs no change
- [x] The tests of one case in the demos are named `<object>.<case>.test.sql`: four in `DemoMSSQL`, one in `Demo.PostgreSQL.Chinook`

## Docs to update
- `docs/llms-full.txt`: §0 (rules 1, 4, 5, 13, 15), §4, §5.1 (the grammar, the examples, the errors), §6, §6.1, §8.1, §9.2, §9.3, §17
- `docs/llms.txt`: the line of the migration file names
- `docs/project/structure.md`, `docs/project/configuration.md`, `docs/deployment/migrations.md`, `docs/deployment/breaking-changes.md`, `docs/deployment/code.md`, `docs/unit-testing/index.md`
- `README.md`: the line of the tests
- One table of all names, the one under "The format", instead of a grammar per folder
- The name `<object>.<case>.test.sql` where the docs say to keep a test next to its object: `docs/llms-full.txt` §8.1, `docs/unit-testing/index.md`, `docs/project/structure.md`. `docs/unit-testing/stored-proc-and-unit-test.md` has it already, `dbo.GetUser.not-found.test.sql`

## Done when
- [x] The names of "The format" are read as the table says, and every name of "What becomes an error" fails with its new name, with unit tests
- [x] No file of the table under "Problem" is read as something else without an error
- [x] One error names all wrong files of a project
- [x] A project of 2.0.0 with the old names in every folder: the error, the renames of its message, and a deployment to a database of 2.0.0 that runs nothing again
- [x] A project with `TestFilePatterns` gets the error that names both steps
- [x] Docs and demos updated

## Notes
- 2026-12-27: the maintainer asked for this task: the names are formed differently for migrations and for code, one format may make sense.
- 2026-12-27: the maintainer: fewer mistakes of the users is the goal, and the main user is an AI.
- 2026-12-27: 66 names that an agent may write, each with what its author meant, were written down by an agent and read by the current code (verified) and by a model of the two new formats (a model, not an implementation). Counted: read as something else without an error, alone in its version or next to a correct migration.

    | Format | Silent, of 66 |
    |---|---|
    | today, without 0099-16 | 40 |
    | the type last, the old order and the short forms still valid, with 0099-16 (the first proposal) | 29 |
    | the strict format | 7 |

- 2026-12-27: 0099-16 is done, says the maintainer. Its code is not in this branch yet (6ac2d3c), so its names above are from its task file.
- 2026-12-27: 0099-16 is implemented, with the names above. What is there for this task: `InvalidScriptNamesException`, one error with all wrong names, each with its right one, and `MigrationFiles.Read`, which checks the names of `Migrations/` on every read of the project. An error already: `008.setup.tests.sql`, `008.migration.setup.test.sql`, `008.breaking.phone-dropped.test.sql`, `008.breaking.setup.test.sql` of the table under "Problem", and `007.phones.setup.test.sql`, `005.test.sql` of "What becomes an error". `Code/` and the other names of `Migrations/` are as before.
- 2026-12-27: details that the tables above leave open, decided while implementing:
    - **A settings file has the whole name of its script**, leading zeros included, ignoring case, in any subfolder. It is compared with the right name of the script, so a script and its settings file are renamed in one round.
    - **The word of a type is not a name**: `007.b.test.sql`, `007.breaking.test.sql`, `007.migration.breaking.sql` are errors. In 0099-16 `005.b.test.sql` was a test, with a hint for a breaking script of DbLive 2 in `MigrationTestFilesException`.
    - **`007.phones.down.sql` is an error that says to delete an undo script.** `undo` or `u` as the last part is an `UndoNotSupportedException`, like `007.undo.sql`, with the name for a file that is the migration.
    - **`settings.json` in `Code/`, `Tests/`, `BeforeDeploy/` and `AfterDeploy/` is an error too**, not only `*.settings.json`. One in a hidden folder (`Code/.vscode/settings.json`) belongs to a tool and is skipped.
    - **The word of a type as the whole name stays valid where the folder takes any name**: `AfterDeploy/test.sql`, `Tests/test.sql`. `breaking.sql` does not. In `Migrations/` `007.tests.sql`, `007.setup.sql` and `007.settings.sql` are migrations.
    - **The message warns when the right name is taken.** DbLive 2 took `GetUser.b.sql` next to `GetUser.breaking.sql`, and a rename without a look would lose a script.
    - **For a file of `Code/` every message has a name that keeps it a code object too**: `dbo-setup.sql`, `test-GetUser.sql`.
- 2026-12-27: verified with the packages 2.0.0 from NuGet, on SQL Server 2025 and PostgreSQL 19: a project with the old names in every folder and `TestFilePatterns` was deployed with 2.0.0 and then renamed only as the errors say, until it was deployed. The first `InvalidScriptNamesException` had all 12 wrong names. The rows of the migrations and the breaking scripts and their times did not change: nothing ran again. The names that are valid for another type (`005.phones.breaking.sql`, `005.phones.test.sql`, `005.phones.undo.sql` as migrations) have errors of their own, one version at a time, so a project with such files needs more runs.

### Other formats considered
- **The old order still valid** (the first proposal): two orders to learn, `007.b.setup.test.sql` stays a breaking script, and a typo stays a migration.
- **The type first in `Code/` too**, `breaking.GetUser.sql`: against the habit of `x.test.ts`, and every test in `Code/` would be renamed.
- **The type required for a migration too**, `007.phones.migration.sql`: closes the two silent names of `Migrations/`, but nearly every migration of every project would be renamed.
- **The type as a folder**, `Breaking/007.phones.sql`: the files of a version are far from each other, and in `Migrations/` a folder means nothing (0099-16).
- **`TestFilePatterns` kept, `.test.sql` always a test besides**: an agent still has to read `settings.json` to name a test, and the list of the types is not closed.

## Result
A name is read as "The format" says, or it is an error with the right name.

- **The parser**: `ScriptFileNameParser` in `src/DbLive/Project` takes the folder and the paths, and gives `ScriptFile`: the type, or what is wrong and the new name. The names of `Migrations/` are in `MigrationFileNameParser`, those of `Code/` in `CodeFileNameParser`. `DbLiveProject` reads every folder by the type of the file and checks the names on every read of the project, after the checks of the folders and before those of the versions. The scripts of DbLive itself (`InternalDbLiveProject`) go through the same parser.
- **The exceptions**: `InvalidScriptNamesException` lists the wrong names of all folders. `BreakingScriptMatchesTestPatternException`, `ObsoleteMigrationSettingsFileException` and `UnknownMigrationSettingsException` are removed. `MigrationItemMustExistsException` and `UndoNotSupportedException` have the new name of a migration of DbLive 2.
- **`TestFilePatterns`** is removed. The key has an error of its own in `InvalidProjectSettingsException`, with both steps.
- No new value in the `dblive` tables: `MinCompatibleVersion` stays.
- **Demos**: the renames of the plan. `Code/test.sql` of `AdventureWorks`, an empty file, is deleted: its name is an error now. The template needed no change.
- **Docs**: one table of all names and one of the wrong ones, in §4.1 of `docs/llms-full.txt` and in "File names" of `docs/project/structure.md`; a rule for agents in §0 (25); the pages listed above, and `docs/unit-testing/migration-tests.md`. `README.md` had three migrations with the type first.
- **Tests**: `ScriptFileNameTests` (the names of both tables; every name that a message suggests is valid itself, checked for all names of up to three parts; one round of renames is enough; a name that is taken), `RenamedFilesTests` for each engine (the old names on a deployed database, the error, the renames, nothing runs again).

## See also
- `done/0099-16-migration-tests.md`: "Rules for the names"
- `1002-test-deployed-as-code.md`: the misnamed tests that no rule for the names finds
