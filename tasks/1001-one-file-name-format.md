---
type: feature
priority: medium
created: 2026-12-27
---
# One format of file names for migrations and code

## Problem
Found while working on 0099-16.

The kind of a file (breaking script, test) is in another place of its name in each folder:

| | `Migrations/` | `Code/` |
|---|---|---|
| Format | `<version>.<type>.<name>.sql`: the type first, then the name | `<name>.<type>.sql`: the name first, then the type |
| Breaking script | `007.breaking.sql`, `007.b.drop-phone.sql` | `breaking.sql`, `GetUser.breaking.sql`, `GetUser.b.sql` |
| Test | `007.phones.test.sql` (0099-16): the type last, as in `Code/` | `GetUser.test.sql`, `test.GetUser.sql` |
| Settings | `007.breaking.settings.json` | none |

Who knows one folder writes the name of the other one by habit, and gets no error (verified on the current code):

| File | DbLive reads it as | What happens |
|---|---|---|
| `Migrations/008.drop-phone.breaking.sql`, `008.drop-phone.b.sql` | a **migration** named `drop-phone`, when it is the only script of version 8 | the column is dropped with the release, not in the breaking phase |
| `Code/breaking.GetUser.sql`, `Code/b.GetUser.sql` | a **code object** | the old procedure is dropped when the code is deployed, not in the breaking phase |

In both cases the previous application still runs and fails, and its data can be gone: the one thing the breaking phase is there to prevent. The deployment test does not find it, because a new database has no old application and no data. An agent makes this mistake easily: rule 15 of `docs/llms-full.txt` teaches `*.breaking.sql` for `Code/`, and a name that DbLive does not know is not reported: "further dot-separated parts are ignored" (§5.1).

When version 8 has its migration in another file, the first one is loud: `DuplicateMigrationItemException`.

After 0099-16 the two orders stand next to each other in one folder: `007.b.drop-phone.sql` and `007.phones.test.sql`.

## Where
- `src/DbLive/Project/MigrationFileNameParser.cs`: the names of `Migrations/`
- `src/DbLive/Project/DbLiveProject.cs`: `CodeBreakingFilePatterns`, `TestSetupFileName`, `GetTestsAsync`
- `src/DbLive/Common/Settings/DbLiveSettings.cs`: `TestFilePatterns`

## Fix
Proposal: **one format, `[<version>.][<name>.]<type>.sql`, the type last in both folders.** A migration file is named as a code file with the version in front:

| Type | `Code/` | `Migrations/` |
|---|---|---|
| none: the object or the migration itself | `GetUser.sql` | `007.phones.sql` |
| breaking script | `GetUser.breaking.sql`, `breaking.sql` | `007.phones.breaking.sql`, `007.breaking.sql` |
| test | `GetUser.test.sql` (`TestFilePatterns`) | `007.phones.test.sql` (0099-16) |
| data of the tests | `setup.test.sql` | `007.setup.test.sql` (0099-16) |

One sentence for the docs: take `<version>.` off, and the rest is read as in `Code/`. 0099-16 has this rule for the tests, this task adds the breaking scripts, and the two folders can share one parser.

- **The old order stays valid.** `003.m.orders.sql` and `007.b.drop-phone.sql` are applied in databases and named so in the docs. A type in the second place wins, as today, so `002.m.test.sql` and `002.b.test.sql` keep their meaning. The short names without `<name>`, `007.migration.sql` and `007.breaking.sql`, are the same in both orders. The docs show only the new order.
- **What it breaks.** `<version>.<name>.breaking.sql` and `<version>.<name>.b.sql` without a type in the second place, a migration today, become the breaking script. It is loud: their version has no migration then, `MigrationItemMustExistsException`. For the mistake above that is the right error. For a real migration, for example of a table `dbo.b`, the fix is `005.m.dbo.b.sql`; the database does not notice, a migration is matched by version and type.
- **Nothing changes in the database**: an applied item is found by version and type, not by its file name (§5.2).

Other ways:
- **Only the new order**, the old one an error: the simplest rule, but every project with `<version>.m.<name>.sql` renames its files.
- **Only an error** for `<version>.<name>.breaking.sql` and `breaking.<name>.sql`: closes the hole, keeps two formats.
- **The type first in `Code/` too**: every `GetUser.test.sql` and `GetUser.breaking.sql` would be renamed.
- **An error for every part of a migration name that DbLive ignores**: finds all typos, but `005.dbo.Users.sql` is a valid and likely name.

Open questions:
- [ ] The format of the proposal, with the old order still valid?
- [ ] In 3.0.0, with the names of 0099-16? Proposal: yes. It changes what a name means, so later it needs 4.0.0, and users would rename files twice.
- [ ] `Code/breaking.<name>.sql` and `Code/b.<name>.sql`: a breaking script, an error, or a code object as today? Proposal: an error for `breaking.<name>.sql`, which gives the right name. `b.<name>.sql` stays a code object: `<schema>.<object>.sql` is a usual name, and `b` can be a schema.
- [ ] The settings file: `<version>.<type>.settings.json` belongs to the type. Is `007.phones.breaking.settings.json` valid too, the name of the script with `.settings.json` for `.sql`? Today it is `UnknownMigrationSettingsException`. Proposal: yes, otherwise the script and its settings have two orders again.
- [ ] The breaking names are fixed and the test names are a setting. Stays so? Proposal: yes. A test under a wrong name is not run, a breaking script under a wrong name destroys data, so its name should be the same in every project.

## Docs to update
- `docs/llms-full.txt`: §0 (rules 1, 4, 13, 15), §4, §5.1 (the grammar, the examples, the errors), §6.1, §9.3 (settings), §17
- `docs/deployment/migrations.md`, `docs/deployment/breaking-changes.md`, `docs/project/structure.md`, `docs/project/configuration.md`
- The names in the demos and in the template: `003.m.orders.sql` of `DemoMSSQL` in the old order

## Done when
- [ ] The open questions answered by the maintainer
- [ ] One rule for the names of both folders, with unit tests for both orders
- [ ] Neither file of the second table under "Problem" runs before the breaking phase without an error, or its case is decided otherwise above
- [ ] A project with the names of today: the same items, or a loud error with the new name
- [ ] Docs updated

## Notes
- 2026-12-27: the maintainer asked for this task: the names are formed differently for migrations and for code, one format may make sense.
- 2026-12-27: verified on the current code with a unit test of `DbLiveProject`: the two tables under "Problem", and that `008.b.drop-phone.sql` without a migration 8 is `MigrationItemMustExistsException`.

## See also
- `0099-16-migration-tests.md`: "Rules for the names"
