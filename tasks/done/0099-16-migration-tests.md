---
type: feature
priority: medium
created: 2026-11-02
closed: 2026-12-27
breaking: true
---
# Tests of a migration on prepared data

## Release note
**A migration that moves data can be tested on rows prepared for it. A file `<version>.<name>.test.sql` in `Migrations` is such a test now, and no longer a migration.** Before, nothing checked a data move: in a test database the migrations run on empty tables, so a wrong `insert ... select` passed all tests and lost rows in production.

```
Migrations/
  007.migration.sql
  007.setup.test.sql           the rows, in the schema before migration 7
  007.phones-moved.test.sql    the check after it, with the assertions of the SQL tests
```

`[SqlFact]` runs each such test in a new database, and so does the MSTest recipe, both without a change of your C#: the earlier versions with their breaking scripts, the rows, the migration, the check. A failed test names the step, and when the rows do not fit, the columns of their tables. `RunAllTestsAsync` and the deployment test do not run these tests, a deployment never does. How to write one: https://zacoders.github.io/DbLive/unit-testing/migration-tests/

To upgrade, build and run the tests, or deploy to a test database. Nothing to do unless an error names your files; nothing runs before it:

- `005.phones.test.sql`, a migration until now, is a test. Rename it to `005.phones-test.sql`. The same for a breaking script with such a name: `005.b.test.sql` → `005.breaking.sql`. An applied file is found by its version and does not run again.
- A migration whose name has more parts and ends with `.test.sql` or `.tests.sql`, such as `005.dbo.Users.test.sql`, stops with `InvalidScriptNamesException`, which gives the new name of each file. `005.test.sql` too.
- When you wrote your own `IDbLiveFixtureBuilder`: `GetBuilderAsync` is called once more for each test of a migration, and must return a new builder with a new database name each time. Without such tests nothing changes.

## Goal
A migration that moves existing data can be tested on data prepared for it: data → migration → check → rollback.

Today a data move is checked nowhere. Every test database is new, so the migrations run on empty tables, and any `insert ... select` passes. The SQL tests run after all migrations and insert their rows into the new schema. An example:

```sql
-- 005.migration.sql
create table dbo.PersonPhones (PersonId int not null, Phone nvarchar(20) not null);
go
insert into dbo.PersonPhones (PersonId, Phone)
select PersonId, Phone from dbo.Person where IsActive = 1;   -- the mistake: inactive persons are left out

-- 005.breaking.sql
alter table dbo.Person drop column Phone;
```

All tests pass. In production the phones of the inactive persons are not moved, without an error, and the breaking phase drops the column: only a backup has them. A mistake in a procedure is fixed by the next release, lost data is not.

It is also the one large hole in the main promise of DbLive, that every change of the database can be verified (0099-05).

## Files
Everything of version 7 starts with its number, the tests too:

```
Migrations/
  007.migration.sql
  007.breaking.sql
  007.setup.test.sql                         the data, in the schema before version 7
  007.phones-moved.test.sql                  a check
  007.old-app-writes-are-synced.test.sql     another check on the same data
```

```sql
-- 007.setup.test.sql
insert into dbo.Person (PersonId, Name, Phone, IsActive)
values (1, 'Ann', '111', 1), (2, 'Bob', null, 1), (3, 'Eve', '333', 0);
```

```sql
-- 007.phones-moved.test.sql
select PersonId, Phone from dbo.PersonPhones;
select 'rows-unordered' as assert;
select * from (values (1, '111'), (3, '333')) v (PersonId, Phone);
```

With the migration of the example above (005 there) this test finds two mistakes: the migration fails on the null phone of Bob, and with that fixed the row of Eve is missing.

Decided by the maintainer, 2026-12-27:
- **The number binds the files, a folder means nothing**, as for the migrations themselves. `Old/7.phones-moved.test.sql` is a test of version 7 and gets the data of `007.setup.test.sql` in another folder.
- **The data is `<version>.setup.test.sql`.** It runs before every test of its version, as `setup.test.sql` does for the tests of its folder in `Tests/` and `Code/`. `GO` is allowed in it and not in a test, as there.
- **One setup per version**, most likely for good: nearly every case is one more row in it, and each test checks its own rows. The one case that does not fit, empty tables, is tested today: in every test database the migrations run on empty tables.
- **No directive or marker in a file.** They are fragile, that is why they were rejected before (`rejected/0099-01-test-helpers.md`).
- **A test is `<version>.<name>.test.sql`**, as in `Code/`: "Rules for the names" below.
- **`[SqlFact]` runs these tests**, no new attribute and no C# in the test project.

### Rules for the names
Decided by the maintainer, 2026-12-27: one strict format of names for all folders (1001). The names of the tests are fixed, and the setting `TestFilePatterns` is removed. Before, on the same day: the tests follow `TestFilePatterns`, without a suffix of their own and without forbidden names.

| Name | The file is |
|---|---|
| `<version>.setup.test.sql` | the data of the tests of this version |
| `<version>.<name>.test.sql` | a test of this version |
| anything else | see 1001: a migration, a breaking script, or an error |

**A test and its data come in a pair**, and both belong to a migration. All of it is checked by the names alone, on every read of the project, so a deployment stops too:

| Mistake | Result |
|---|---|
| a test without a setup, a setup without a test, two setups of one version | an error that names the file to add or to remove |
| `007.<name>.setup.test.sql`, a second setup by the look of it | an error with the rule of one setup per version |
| a test or a setup of a version without a migration | `MigrationItemMustExistsException` |
| `007.phones.tests.sql`, `007.setup.tests.sql`, `007.b.setup.test.sql`, `007.breaking.dropped.test.sql` | an error of 1001 with the right name, also when version 7 has no migration |
| `007.setup.sql`, when version 7 has its migration | `DuplicateMigrationItemException`, a second migration 7 |
| `setup.test.sql` without a number | `InvalidMigrationVersionException` |

Two messages need a hint, because the author may have meant the other thing: a duplicate says how a test and its data are named, and a version without a migration says how to keep the file a migration, `005.phones-test.sql`.

A test and its setup can be edited at any time, also after their migration was applied: no checksum, no row in the `dblive` tables.

**Breaking, in 3.0.0.** A migration named `005.phones.test.sql` is a test now. It is always loud: such a file is the only migration of its version, so the version has none left. The fix is a name without the dot, `005.phones-test.sql`: an applied migration is matched by version and type, and its checksum is of the content, so the database does not notice.

### A typo that makes the data a migration
A misspelled name of the setup could bring the test data into production, as a migration. The deployment would insert the test rows, and it cannot be taken back: no undo, and without the file the next deployment fails with `DatabaseAheadOfProjectException` (§5.2).

With 1001 a typo after a dot is an error, whatever else the version has: `008.setup.tests.sql`, `008.b.setup.test.sql`. The rest needs all of this together: the name has no type at all, as in `008.setup.sql` or `008.test-data.sql`, its version has no migration, and that version has no test that is recognized as one. This rest is accepted: both are good names for a migration.

## Direction: every test in a database of its own
The main direction for now (2026-12-27, maintainer), not a final decision. The other designs are in Notes, "Other variants considered".

```
for each test of version 7:
    new database → migrations 1-6 → breaking scripts 1-6 → 007.setup.test.sql → migration 7 → check → drop the database
```

Decided:
- 2026-11-02: the test data never reaches another test or the next version.
- 2026-11-02: migration tests run in a mode of their own, never in a production deployment. Since 2026-12-27 that is `[SqlFact]`, each in a database of its own.
- 2026-11-02: separate tests, not one test that chains all steps: a later step would run on whatever the earlier steps left, not on data prepared for it.
- 2026-11-02: a test is two files, the data and the check, as `setup.test.sql` and a SQL test are.
- 2026-12-25: the data is prepared before the migration, in the old schema. After it, the test would be a SQL test with `setup.test.sql`.
- 2026-12-27: every migration test is a test case of its own in the test run, as a SQL test is with `[SqlFact]`.
- 2026-12-27: a migration test is needed for one iteration, until its migration is in production, and is turned off then. So a project has a few of them at a time, and their time does not add up.
- 2026-12-27: the breaking scripts of all earlier versions have run when the migration is tested, and the test runs once, in this state only. Why: "The breaking scripts of the earlier versions" below.

How it works (proposal; tried in a prototype on both engines, see Notes):
- **Two deployments, as in production**: one up to the version before 7, with the breaking scripts, then the data in a transaction of its own, committed, then one up to 7, without its breaking script. The check runs as a SQL test does, in a transaction that is rolled back.
- **A deployment up to a version** needs no new option: the deployer gets a smaller `ProjectSnapshot`, with the migrations up to the version and without the code, the breaking scripts of `Code/` and AfterDeploy. The check for `CodeNotDeployedException` passes, because the project has no code file then. BeforeDeploy scripts, migrations and their breaking scripts run.
- **Discovery**: `DbLiveSqlTests.Get` returns the migration tests after the SQL tests, so `[SqlFact]` and the MSTest recipe get them without a change. Each is named by its path and can run alone, also when a filter chose only that one.
- **The run**: `RunTestAsync` of the tester of `DbLiveTestDatabase` recognizes a migration test and gets one more database from the fixture builder. So:
  - `GetBuilderAsync` of `IDbLiveFixtureBuilder` is called more than once per fixture; its documentation says once;
  - a builder that always gives the same database must fail, not run the test in the database of the fixture, and only a database that the test created is dropped;
  - the tester of a plain `DbLiveBuilder` has no fixture builder: `RunTestAsync` refuses a migration test there, it never creates a database on that server.
- **`RunAllTestsAsync` does not run them**: it works on a database that is already deployed. So a project with `[SqlDeployFact]` and without `[SqlFact]` does not run them either; the docs and the log say so.
- **The error of the data step shows the tables.** Its author has to know the schema before version 7, which no file holds: it is the sum of all earlier migrations. When the setup fails, the message lists the columns, the foreign keys and the checks of the tables it names, from the schema snapshot of the deployment test.
- **Turned off** = the files of the test are deleted, once every production database has the migration; git keeps them. No flag for it. A test that stays only takes time, with one exception: a migration with a lower version that is merged later and changes the same table can break its setup (not verified). A filter on `Migrations/` leaves the migration tests out of a run.

Why this one:
- One mechanism, the same on both engines: the data and the migration commit as in production, `TransactionWrapLevel: None` included.
- No limits of a transaction or of a snapshot: a value added to a PostgreSQL enum can be used in the check, In-Memory OLTP needs nothing special.
- The time of a deployment per test is small (measured, Notes): on SQL Server about 1 s with 10 migrations and 6 s with 300, on PostgreSQL 0.3 s and 3 s. If it is ever too slow, the snapshot of variant C can come behind it without a change of the files.
- The check runs before the breaking script of its version, so it can also test the sync trigger of an expand/contract migration: it writes the old column, as the previous application does, and reads the new table. A SQL test cannot, it also runs after the breaking phase, where the old column is gone.

Limits, for the docs with those under "Scope":
- Every other migration still runs on empty tables. A `not null` column without a default is found only when its migration has a test. Such a mistake stops the release, it does not lose data without an error as the example does.
- When the migration fails on one row of the setup, all tests of the version fail, with the same error.
- Rows that earlier migrations insert are in the tables too (`DemoMSSQL`: 006 inserts three persons). The check selects its own rows. A test that needs only such rows still has a setup, with a comment in it.
- A breaking script has no migration test ("Scope"). `007.breaking.dropped.test.sql` is an error (1001).
- `[SqlFact]` deploys the whole project first, so a broken later migration fails the migration tests too.
- The code objects do not exist yet when the migrations run, so a trigger of `Code/` does not fire during the move, and in production the one of the previous release does. Reference data that `AfterDeploy/` fills is not there either.
- A breaking script of an earlier version that uses an object of `Code/` fails in such a test, because the code is not deployed.
- A mistake that needs both rows and a breaking script that has not run is not found. Example: the sync trigger of version 6 is still there and fires during migration 7. It takes both versions in one release, or a postponed breaking phase.

### The breaking scripts of the earlier versions
The rule (maintainer, 2026-12-27): a migration works both with the breaking scripts of the earlier versions applied and without them. Production has both states: applied when the versions were in different releases, not applied when they are in one release. DbLive does not know the releases.

One run of the test is enough, because the other state is tested already:

| Mistake in migration 7 | Found by |
|---|---|
| It fails **without** them: `005.breaking.sql` drops `Person.Phone`, and migration 7 adds a column `Phone` again | `[SqlFact]` and `[SqlDeployFact]`, today: on a new database all migrations run before the first breaking script |
| It fails **with** them: migration 7 reads `Person.Phone` | nothing today; the migration test |

- Two runs would double the time, and one data file does not always fit both states: when `005.breaking.sql` drops a `not null` column, the insert needs the column before it and fails on it after.
- When both versions are in one release, migration 7 that reads `Person.Phone` works in production, and its test fails. That is right: it stops working as soon as the versions reach a database one by one. The fix is to move the drop to `007.breaking.sql`.
- The order is all migrations 1-6, then all breaking scripts 1-6, as on a new database today, not version by version. An old migration of the project may break the rule, and an applied migration cannot be changed: version by version, every migration test would fail on it. So only the tested migration is held to the rule.
- A migration without a test of its own is still not checked in the state with them. Deploying the previous release first would do it: the proposal in `ideas/migration-breaking-change-check.md`.

## Scope
Decided 2026-12-25 (chat with the maintainer): start with the smallest form, the migration test only: the data before the migration, the check after it, with the assertions of the SQL tests (`docs/llms-full.txt` §8.3). A version may have several tests; since 2026-12-27 they share the data ("Files").

Not in this task, each can come later:
- a breaking test: data → migration → breaking → check, for what the breaking script does to the data;
- a test that a migration must fail on bad data;
- a setting that switches off the foreign keys for the migration tests. Until then the setup fills the referenced tables, or switches the keys off itself, as `setup.test.sql` does (`docs/unit-testing/index.md`, "Replacing dependencies").

What such a test does not show, for the docs: data that nobody thought of (a run on a copy of production is still worth it for a complex move), the time a migration takes and the locks it holds on a large table.

## Open questions
Answered before the work starts:
- [x] **Where the files are and how they are named.** Next to the migration, by its number (2026-12-27): "Files" above.
- [x] **Have the breaking scripts of the earlier versions run when a version is tested?** Yes, all of them, in one run (2026-12-27): "The breaking scripts of the earlier versions" above.
- [x] The name of the attribute, and where it takes the fixture builder from? No new attribute: `[SqlFact]`, and the test database has the builder of its fixture (2026-12-27).
- [x] A test for a version that the project does not have is an error? Yes, in a deployment too (2026-12-27): "Rules for the names" above.
- [x] The new names make a migration named `005.phones.test.sql` an error. In 3.0.0, with the other breaking changes (`0099-unit-testing-improvements.md`, "Release")? Yes (2026-12-27); otherwise it needs 4.0.0.
- [x] BeforeDeploy scripts run in both deployments of a test, as in production? Yes (2026-12-27), a migration may use what they create.
- [x] `007.<name>.setup.test.sql`, a second setup of a version by the look of it, is an error? Yes (2026-12-27); otherwise it is a test named `<name>.setup` and fails for its missing assert.
- [x] A test may be edited after its migration was applied? Yes (2026-12-27).
- [x] A suffix of its own and forbidden names (`.setup.tests.sql`, `.tests.sql`), or the patterns of the project? First the patterns, and no forbidden names; then `.test.sql` for every project, and an unknown type is an error (1001, 2026-12-27).

## Plan
- [x] The questions "before the work starts" answered by the maintainer
- [x] The project reads the files: the names of 1001, the binding by version, the pairs, the errors of "Rules for the names" with their hints
- [x] Deployment up to a version, internal: a filtered `ProjectSnapshot`
- [x] The run of one test in `DbLive.Testing`, from the new database to its drop
- [x] `DbLiveSqlTests.Get` and the tester of `DbLiveTestDatabase`; the documentation of `IDbLiveFixtureBuilder.GetBuilderAsync`
- [x] The failure message names the version and the step: the deployment before it, the data, the migration or the check. A failed setup lists the tables it names
- [x] A migration test in the demo of each engine. `DemoMSSQL` has a migration for it: 007 moves the phones to `PersonPhones`, its breaking script drops the column, and no test checks the move or the sync trigger

## Docs to update
- `docs/llms-full.txt`: §0 (a rule: a migration that moves or changes existing rows has a migration test), §4 (the row of `Migrations`), §5.1 (the names and their errors), §8.1 (discovery) and a new section in §8, §11.4 to §11.6, §13.2, §17 (errors), §18.5 and §18.7 (a data move has a migration test), §18.12 (MSTest runs them too), §19 (the limitation of 0099-05 removed)
- `docs/llms-full.txt` §5.5 and `docs/deployment/breaking-changes.md`: the rule that a migration works with and without the breaking scripts of the earlier versions; a drop of what it reads goes to its own breaking script
- `docs/llms.txt`
- `docs/unit-testing/index.md` or a new page next to `deployment-tests.md`; `docs/deployment/migrations.md`; `docs/project/structure.md`
- `README.md`, `docs/index.md`: the block of 0099-05 can promise the check of data moves

## Done when
- [x] Migration tests on SQL Server and PostgreSQL, with unit and integration tests
- [x] Every migration test is a test case of its own, and one of them can run alone
- [x] A test project with `[SqlFact]`, and one with the MSTest recipe, run them without a change of their C#
- [x] The example above: both mistakes fail the test, the corrected migration passes
- [x] The names are those of 1001
- [x] Every mistake of "Rules for the names" gives its error and stops a deployment
- [x] A migration that reads a column dropped by the breaking script of an earlier version fails its test
- [x] A migration with `TransactionWrapLevel: None` can be tested
- [x] A project without migration tests: `[SqlFact]`, `[SqlDeployFact]` and a production deployment do the same as before
- [x] Docs updated

## Notes
- 2026-11-02: came up as an idea after 0096-32 and 0096-32-02 (`tasks/ideas/migration-step-tests.md`), with tests for the migration, the breaking script and the undo.
- 2026-11-06: no undo test, undo scripts are removed (0096-46). The data compare through undo is rejected with them (`rejected/undo-test-data-round-trip.md`).
- 2026-12-24: an agent that went through the testing features as a user proposed the smallest form, and named this the one large feature it would build.
- 2026-12-25: the maintainer took the idea into work in that form, with the questions above. The one about earlier breaking scripts is new.
- 2026-12-25: a prototype of variant B in a copy of the repository, on SQL Server 2025 and PostgreSQL 18, with the three deployments of `DbLiveDeploymentTest`. In it the data was visible to every SQL test; the pass of its own is not tried. Verified on both engines, except the demo (SQL Server only):
  - the example: today it passes. With the data the null phone fails migration 005, and with that fixed the check reports the row of Eve (`Expected rows not found: 1`, `3, "333"`). The corrected migration passes, also with `TransactionWrapLevel: None` and with the project in one transaction (`Deployment`); on PostgreSQL also a `do` block with `commit` and `create index concurrently`;
  - a later migration 006 with a `not null` column without a default passes today and fails on the data of version 4; a unique index on duplicates fails on it too;
  - a deployment with the public `DeployParameters` did not run the data;
  - data that every SQL test sees breaks tests: with two rows in `dbo.Orders`, 3 of the 14 tests of `DemoMSSQL` fail on the primary key, which their arrange sets itself, or on the row count. With ids from 1000001 one still fails, `Tests/Orders/select-order.test.sql`, which counts the rows of the whole table.
- 2026-12-25: about a database per test, then one of the answers to `TransactionWrapLevel: None`: such a test is needed only until its migration is applied to every database, because an applied migration does not change. So a project has a few of them at a time, and the time of a deployment per test matters less.
- 2026-12-27: the mechanism of variant C in plain SQL, without DbLive, in Docker. A table at version 6, committed test data, a migration 7 in several commits (a new table, the move, a dropped column, the row of version 7), the check, the revert. Verified on SQL Server 2025, PostgreSQL 18 and 13:
  - SQL Server: after the revert the rows, the new table, the dropped column, the identity value, the row of version 7 and `read_committed_snapshot`, which the migration switched on, are as before. PostgreSQL: a `do` block with `commit` and `create index concurrently` run in the copy, and the source database is unchanged;
  - time, a rough measure (the engines ran at the same time on one machine):

    | | small database | about 100 MB |
    |---|---|---|
    | SQL Server 2025: snapshot | 0.2 s | 0.2-1 s |
    | SQL Server 2025: revert | 0.5 s with the drop of the snapshot, the first one 2.1 s | 1.7-3.6 s |
    | PostgreSQL 18: copy / drop | 0.1-0.2 s / 0.1-0.4 s | 1.4 s / 1.0 s |
    | PostgreSQL 13: copy / drop | 0.2-0.3 s / 0.1 s | 2.4 s / 0.1 s |

  - PostgreSQL: with one other session in the source database `create database ... template` waits a few seconds and fails with `source database "t" is being accessed by other users`;
  - PostgreSQL: `alter type ... add value` and the use of the value in one transaction fail with `unsafe use of new value`, with a commit between them they pass;
  - In-Memory OLTP, a database with a `memory_optimized_data` filegroup: SQL Server 2017 fails at `create database ... as snapshot of` with Msg 10794; 2022 and 2025 create the snapshot and fail at the revert with Msg 3138 (`FILESTREAM BLOBs are present`).
- 2026-12-27: a copy on SQL Server too, by backup and restore, instead of the snapshot: 0.2 s and 0.8 s on a small database, 0.4 s and 1.4 s on about 100 MB (verified). The snapshot is preferred: the backup file stays on the server, which matters with `MsSqlFixtureBuilder` (a server of the user), and a snapshot leaves nothing after its drop.
- Prior art: Sqitch has a `verify` script per change, run after the deployment. It has no test data. Three tools put prepared data in before a migration (their docs, read 2026-12-27): Atlas (`atlas migrate test`: migrate to the version before, insert, migrate, check, in one file), django-test-migrations (`migrate_from`, `prepare()`, `migrate_to`), pytest-alembic (`before_revision_data`: rows bound to the revision under test, as here; its page describes no check of the result).
- For the later parts, from the idea (not verified):
  - Foreign keys off for the whole test, migration included: switching them back on before the migration checks the fake rows and fails. Then cascade actions do not run, and a migration that adds a foreign key fails on fake rows, so such a test needs the keys on.
  - SQL Server: `alter table ... nocheck constraint all` switches off foreign keys and check constraints and is transactional. PostgreSQL: `session_replication_role = replica` needs a superuser and also switches off ordinary triggers, the sync triggers of an expand/contract migration included; `alter table ... disable trigger all` needs a superuser too. Dropping the keys in the test transaction needs only the owner of the table, but a migration that drops or changes such a key by name fails.
- 2026-12-27: the time of a deployment to a new database, with DbLive, migrations only, in Docker, three runs each (verified). A generated migration creates a table, an index and a column. A rough measure, both engines at the same time on one machine:

    | Migrations | SQL Server 2025 | PostgreSQL 18 |
    |---|---|---|
    | 10 | 0.9-1.0 s | 0.3 s |
    | 100 | 2.5-2.6 s | 1.2 s |
    | 300 | 6.2-6.4 s | 3.2 s |

  `AdventureWorks` (11 large migrations) takes 4.8-5.6 s, `Demo.PostgreSQL.Chinook` 0.6 s, two runs each.
- 2026-12-27: the maintainer proposed a database per test with these reasons: the tests are seen one by one in the test run, and each is needed for one iteration only. With the measure above, which has no breaking scripts in it, it became the main direction instead of variant C.
- 2026-12-27: the first proposal was to test without the breaking scripts of the earlier versions, as the test deployments of today. The maintainer's rule and the table in "The breaking scripts of the earlier versions" turned it around: that state is tested already, the one with them is not. From the code of the test deployments, not from an experiment.
- 2026-12-27: a prototype of this design in a copy of the repository, on SQL Server 2025 and PostgreSQL 19, run by the unchanged `[SqlFact]` classes of `DemoMSSQL.Tests` and `Demo.PostgreSQL.Chinook.Tests`. Verified:
  - with the files as they are named now: the tests pass on both engines, about 1 s per test on SQL Server (7 migrations) and 0.5 s on PostgreSQL; the files find each other by number across folders (`Old/7.<name>.test.sql`); the sync trigger of `DemoMSSQL` 007 can be tested; the names by `TestFilePatterns`, also with `*.spec.sql`, `*.tests.sql`, `test_*.sql` and `*test*.sql`; the errors of "Rules for the names" on every read of the project, except the one for `007.<name>.setup.test.sql` and the two hints;
  - with an earlier naming, the same mechanism: rows that the migration loses fail the check; a migration that reads a column dropped by an earlier breaking script fails at the migration step (SQL Server); a setup with a wrong column fails with the columns of the table in the message (SQL Server); the MSTest demo runs the tests without a change;
  - of the unit tests of DbLive two fail, both expected: one compares the `Tester` object of `DbLiveTestDatabase`, one the list of the test files of the demo.
- 2026-12-27: what an agent expects. Two agents that saw only parts of the public docs and a demo project, not this task, were asked to write such a test by guessing. Both put the data and the check into one file with a comment between them, and both expected `[SqlFact]` to run it without new C#. One put it next to the migration, the other into `Tests/`. Both read the earlier migrations to find the columns of the table; one asked for an error that lists them.
- 2026-12-27: a third agent looked for silent mistakes in the formats. The two worst: a new attribute (the file is there, no test class runs it, the build is green), and test data in a file that is a migration after a typo in its name.
- 2026-12-27: the same agent compared the rules for the names, with a model of them that uses the pattern matching of DbLive. It chose the patterns of the project without the version, and pairs instead of forbidden names. Of 72 combinations of names for the data and the test (version 7 has a migration, version 8 has none), the data became a migration or a breaking script without an error in 30 with no extra rule and in 16 with the pairs.
- 2026-12-27: the maintainer chose the strict format of 1001, and with it fixed names for the tests. The names by `TestFilePatterns`, which the prototype above has, are dropped. Reason: with a pattern of its own, such as `*.spec.sql`, a project deploys `GetUser.test.sql` as code (verified), and that is the name an agent writes.
- 2026-12-27, found while implementing:
  - All mistakes in the names of `Migrations/` are found on every read of the project, so also at the discovery of `[SqlFact]` and in `RunAllTestsAsync`. Before, the errors of the migrations came only when a deployment loaded them.
  - No name of a migration is offered for a file named as test data, on purpose: whoever follows the hint would deploy the test rows.
  - A breaking script of 2.0.0 can have the name of a test too, `002.b.test.sql` or `002.breaking.test.sql`. It is as loud as `005.phones.test.sql`: the test has no setup, and the error gives the name `002.breaking.sql`.
  - The test creates its database itself, before the first deployment, and fails when it exists. So only a database that the test created is changed and dropped (verified on both engines with a builder that gives an existing database).
  - The two mistakes of the example, the dropped column, `TransactionWrapLevel: None`, a project in one transaction, a value added to a PostgreSQL enum, a renamed applied migration: integration tests, verified on SQL Server 2025 and PostgreSQL 19.
  - The filters `DisplayName~007.phones-moved` and `DisplayName!~Migrations/` work on xUnit, `Name~` and `Name!~` on MSTest (verified on the demos).
  - `Demo.PostgreSQL.Chinook` had no migration that changes rows, so it got one, `20261227120000.fill-billing-state.sql`.
  - 0099-05 is not done yet, so §19 has no limit of it to remove, and `README.md` and `docs/index.md` have no block to change. 0099-05 itself is corrected.
  - A note in 1001 says that this task was done already. Its code was not found in any branch, so it was written here.

### Other variants considered
Not rejected: the direction above is the main one for now.

#### The files, other forms
About the files only, the mechanism is the same. All from 2026-12-27.
- **A folder of its own**, `MigrationTests/007/null-phone/data.sql` and `check.sql`, with a setting for its name: the first proposal of this task. Far from the migration, a new folder and a new setting to learn.
- **One file with a directive between the data and the check**, `-- dblive: migrate`: the data and the expected rows are seen together. Rejected by the maintainer: directives are fragile.
- **One file with a result set between them**, `select 'migration' as act;`, that C# waits for (an idea of the maintainer): the server does not stop there. While the client is at that result set, the statements after it have run, and a check that reads a new column fails the script before its data is inserted (verified on both engines). So the file would have to be split by its text, a directive again.
- **A folder per version with a plain `setup.test.sql`**, `Migrations/007/setup.test.sql`: the maintainer: in `Migrations/` the number binds the files, folders only organize them.
- **`<version>.data.sql`**: a valid migration name today, and a likely one for seed data.
- **A C# API** (deploy up to a version, run SQL, migrate, check) in a `[Fact]`: every test has to assert the result itself, and the tests of the database would no longer be all in SQL.
- **The patterns of the project**, `TestFilePatterns`, on the name without the version: decided first, replaced by the fixed `.test.sql` when 1001 removed the setting.
- **The patterns on the whole name, version included**: `005.test.sql` and `005.t.sql` would be tests, and `test.*.sql` could never match.
- **A type for it**, `007.test.phones.sql` and `007.setup.sql`: `001.setup.sql` is a likely name of a real migration.
- **Forbidden names**: `.setup.tests.sql` (decided and taken back on 2026-12-27) is one typo of many. An error for every unknown part after the name covers them all; it was not chosen here at first, because `005.dbo.Users.sql` is a valid migration today (§5.1), and is a part of 1001 now.
- **A new attribute** instead of `[SqlFact]`: in a project that has only `[SqlFact]` nothing runs the files, and nothing says so.

#### Variant A: a test per data case, rolled back
Versions are deployed one by one, because the tests of version 5 need the database at version 4:

```
database at version 4
test 1:  begin → data → migration 5 → check → rollback
test 2:  begin → data → migration 5 → check → rollback
migration 5                              (for good, on a database without test data)
```

Against it: a migration with `TransactionWrapLevel: None` cannot run inside the transaction of a test (`create index concurrently`, `alter database`, a `do` block with `commit`), and large data moves are often written this way (§18.7), so it needs a second mechanism. On PostgreSQL a value added to an enum cannot be used before the commit (verified), and `alter table` on a table with pending deferred constraint checks fails.

#### Variant B: a line of test data
Proposed by the maintainer 2026-12-25: the data is a line of scripts of its own, not connected with the production deployment. A test deployment runs them, a production deployment does not.

```
Migrations/004.migration.sql
TestData/004.persons.sql           the data, in the schema of version 4
Migrations/005.migration.sql       the move runs on rows
TestData/person-phones.test.sql    the check: a SQL test, with the usual assertions
```

How it works (proposal):
- **The version in the name** says which schema the data is written for. A file of version V runs after every migration with a version up to V and before the next one, in a transaction of its own. A migration V need not exist, so it works with timestamp versions too.
- **A folder of its own**, `TestData/` (a setting, like the other folders), not `Migrations/`: there `5.testing.data.sql` without a migration 5 is a migration, and a production deployment runs it (verified).
- **Never in production**: no public flag. An internal one, like `DeployParameters.RecreateDatabase`, is set only by the test deployments of `DbLive.Testing`.
- **The checks** are the files of `TestData/` that match `TestFilePatterns`, as in `Code/`. They run after the release and again after the breaking phase, so they also show what the breaking scripts do to the data.
- **A pass of its own**: `[SqlDeployFact]` does what it does today, and when the project has `TestData/`, it deploys once more to a second new database, with the data, and runs only the checks of `TestData/` there. `[SqlFact]` does not change. Reason: rows that every SQL test sees break tests that exist (Notes).
- The data files have no checksum and no row in the `dblive` tables: every test database is new, so they can be edited at any time.

For it:
- Every later migration runs on the rows too, without a new test: a `not null` column without a default, a unique index on duplicates, a constraint that existing rows violate. On empty tables all of them pass.
- One mechanism: the migrations commit as in production, `TransactionWrapLevel: None` included.
- No new kind of check, no new test attribute, nothing new for MSTest.

Against it:
- One set of data: no test that a migration must fail on bad data, and a failed migration hides what comes after it.
- The checks see the end of the line, not the state after each version. A later migration that changes the table changes the check.
- It takes back two decisions of 2026-11-02 ("Direction"): the data does reach the next version, and the versions are one chain. The reason was that a later step runs on what the earlier steps left, not on data prepared for it. Here the data for migration 9 goes to `008.<name>.sql`, but the older rows are there too.

`None`, the place of the files and how they run are answered by its design. The breaking scripts of the earlier versions have not run when a migration runs, as in the test deployments of today.

Open in variant B:
- The pass with the data: a part of `[SqlDeployFact]` (nobody forgets to add it), or a test that the project adds itself?
- One failed check fails the one case of `[SqlDeployFact]`, and the message names the files. Enough, or a test case per check?
- `IDbLiveFixtureBuilder.GetBuilderAsync` is documented as "called once per fixture"; the second pass calls it twice.

#### Variant C: a test per data case, on a snapshot
Proposed by the maintainer 2026-12-27: variant A with a snapshot of the database in place of the transaction of the test.

```
deploy up to version 6
for each test of version 7:
    snapshot → data → migration 7 → check → revert to the snapshot
migration 7                              (for good, on a database without test data)
next version
```

How it works (proposal; the mechanism is verified in plain SQL, not in DbLive, see Notes):
- **SQL Server**: `create database ... as snapshot of`, then `restore database ... from database_snapshot`. **PostgreSQL** has no snapshot of a database to revert to: the test runs in a copy, `create database ... template`, which is dropped after it, and the database itself stays at version 6. The result is the same.
- **Only a version with tests gets a snapshot.** The other versions are deployed as usual, so the price depends on the number of tests, not of versions.
- **The `dblive` tables are reverted too.** Version 7 is not applied again, and the usual deployment applies it for good.
- **The snapshot and the revert are between deployments, not inside one.** The copy on PostgreSQL fails while another session uses the database, and the revert on SQL Server needs the database for itself, but the deployment lock keeps a session in it for the whole deployment (`AcquireDeploymentLockAsync` in `MsSqlDA.cs` and `PostgreSqlDA.cs`). The idle connections of the pool are closed before both.
- **A deployment up to a version**, internal, runs migrations only. AfterDeploy scripts must be skipped in it: today they run in every deployment, also with all flags of `DeployParameters` off, and they may need the code or the tables of a later version.

For it:
- One mechanism: the data, the migration and the check commit as in production, `TransactionWrapLevel: None` included. PostgreSQL: a value added to an enum can be used in the check; in variant A it cannot (verified).
- The decisions of "Direction" stay: the test data reaches no other test and no later version.
- The check sees the state right after its migration, so a later migration does not change it. A test that a migration must fail on bad data is possible later.

Against it:
- Every other migration still runs on empty tables. A `not null` column without a default is found only when its migration has a test; variant B finds it without one. Such a mistake stops the release, it does not lose data without an error as the example does.
- In-Memory OLTP: no such tests on SQL Server. 2017 does not create the snapshot, 2022 and 2025 create it, but the revert fails (verified). To start with, an error that says so.
- Objects of the server (logins, jobs) are not reverted: a migration with `create login` fails when it runs again, unless it checks that the login exists (not verified).
- Azure SQL Database has no database snapshots (not verified), so the tests need SQL Server.
- The tests share one database that moves from version to version, so they do not run alone or in any order, and a test case of its own per test is hard to give.

## Result
A migration is tested on prepared rows, as "Files" and "Direction" describe: `<version>.setup.test.sql` and `<version>.<name>.test.sql`, one new database per test, run by `[SqlFact]` and the MSTest recipe without a change of their C#.

- **Names**: `MigrationFiles` and `MigrationTestFileNameParser` in `src/DbLive/Project`. New exceptions `InvalidScriptNamesException` (all wrong names in one error; 1001 can extend it) and `MigrationTestFilesException` (the pairs of all versions in one error). `MigrationItemMustExistsException` and `DuplicateMigrationItemException` have the hints. The other names of 1001 are not a part of this task: the old order, the short forms, unknown types and `TestFilePatterns` are as before.
- **Deployment up to a version**: `ProjectSnapshot.UpToMigration`, with the internal `DeployParameters.UpToMigrationVersion`.
- **The run**: `MigrationTestRunner` and `TestDatabaseTester` in `src/DbLive/Testing`. The tester of `DbLiveBuilder.CreateTester()` refuses such a test with `NotSupportedException`; `RunAllTestsAsync` logs how many it did not run.
- **The data step**: `NamedTables` in `src/DbLive/Schema` lists the columns, foreign keys and checks of the tables that a failed setup names.
- No new value in the `dblive` tables: `MinCompatibleVersion` stays.
- **Demos**: two tests of migration 007 in `DemoMSSQL`, the move and the sync trigger; a new migration with a test in `Demo.PostgreSQL.Chinook`.
- **Docs**: a new page `docs/unit-testing/migration-tests.md`, §8.6 of `docs/llms-full.txt`, the rule about the earlier breaking scripts in `docs/deployment/breaking-changes.md`, and the pages listed above.
- **Tests**: `MigrationTestFilesTests`, `MigrationTestRunTests` and `NamedTablesTests` (unit), `MigrationTestTests` for each engine (integration), and the recipe without xUnit in `TestsWithoutXunitRecipeTests`. The demos run their migration tests on xUnit v3 and MSTest.

## See also
- `1001-one-file-name-format.md`: one strict format of names for all folders. The rule for the names here is its part for the tests
- `1002-test-deployed-as-code.md`: a test under a wrong name is found by the assert it returns
- `done/0099-08-rerun-deadlocked-tests.md`, `done/0099-08-01-tests-see-objects-of-other-tests.md`: schema changes inside the rolled-back transaction of a test
- `ideas/migration-breaking-change-check.md`: also needs a deployment up to a version, with a schema snapshot after each
