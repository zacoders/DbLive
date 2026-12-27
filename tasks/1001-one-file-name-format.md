---
type: feature
priority: medium
created: 2026-12-27
breaking: true
---
# One strict format of file names for migrations and code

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
- [ ] One parser for the names of all folders: the folder and the file name in, the kind of the file or an error with the new name out
- [ ] One exception with all wrong names. It replaces `BreakingScriptMatchesTestPatternException` (a file has one type now), `ObsoleteMigrationSettingsFileException` and `UnknownMigrationSettingsException`; `UndoNotSupportedException` stays, its message says what to do instead of an undo script, and covers `007.phones.undo.sql` too
- [ ] `TestFilePatterns` removed, with its own error
- [x] The migration tests of 0099-16 by the fixed names (done in 0099-16)
- [ ] In `DemoMSSQL` `003.m.orders.sql` → `003.orders.sql`; in `Demo.PostgreSQL.Chinook` `20260208142812.migration.settings.json` → `20260208142812.indexes.settings.json`; `TestFilePatterns` out of `settings.json` of `DemoMSSQL` and `AdventureWorks`. The template needs no change
- [x] The tests of one case in the demos are named `<object>.<case>.test.sql`: four in `DemoMSSQL`, one in `Demo.PostgreSQL.Chinook`

## Docs to update
- `docs/llms-full.txt`: §0 (rules 1, 4, 5, 13, 15), §4, §5.1 (the grammar, the examples, the errors), §6, §6.1, §8.1, §9.2, §9.3, §17
- `docs/llms.txt`: the line of the migration file names
- `docs/project/structure.md`, `docs/project/configuration.md`, `docs/deployment/migrations.md`, `docs/deployment/breaking-changes.md`, `docs/deployment/code.md`, `docs/unit-testing/index.md`
- `README.md`: the line of the tests
- One table of all names, the one under "The format", instead of a grammar per folder
- The name `<object>.<case>.test.sql` where the docs say to keep a test next to its object: `docs/llms-full.txt` §8.1, `docs/unit-testing/index.md`, `docs/project/structure.md`. `docs/unit-testing/stored-proc-and-unit-test.md` has it already, `dbo.GetUser.not-found.test.sql`

## Done when
- [ ] The names of "The format" are read as the table says, and every name of "What becomes an error" fails with its new name, with unit tests
- [ ] No file of the table under "Problem" is read as something else without an error
- [ ] One error names all wrong files of a project
- [ ] A project of 2.0.0 with the old names in every folder: the error, the renames of its message, and a deployment to a database of 2.0.0 that runs nothing again
- [ ] A project with `TestFilePatterns` gets the error that names both steps
- [ ] Docs and demos updated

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

### Other formats considered
- **The old order still valid** (the first proposal): two orders to learn, `007.b.setup.test.sql` stays a breaking script, and a typo stays a migration.
- **The type first in `Code/` too**, `breaking.GetUser.sql`: against the habit of `x.test.ts`, and every test in `Code/` would be renamed.
- **The type required for a migration too**, `007.phones.migration.sql`: closes the two silent names of `Migrations/`, but nearly every migration of every project would be renamed.
- **The type as a folder**, `Breaking/007.phones.sql`: the files of a version are far from each other, and in `Migrations/` a folder means nothing (0099-16).
- **`TestFilePatterns` kept, `.test.sql` always a test besides**: an agent still has to read `settings.json` to name a test, and the list of the types is not closed.

## See also
- `done/0099-16-migration-tests.md`: "Rules for the names"
- `1002-test-deployed-as-code.md`: the misnamed tests that no rule for the names finds
