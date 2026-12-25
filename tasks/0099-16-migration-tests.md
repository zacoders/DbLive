---
type: feature
priority: medium
created: 2026-11-02
---
# Tests of a migration on prepared data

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

## Two variants
Not decided (2026-12-25, maintainer: still thinking). There are two designs: **variant A**, a test per data case that is rolled back, and **variant B**, a line of test data that runs between the migrations of a test deployment. The scope, the open questions (but the first one), the plan, the docs and "Done when" are written for variant A; "Variant B" says what it changes.

## Scope
Decided 2026-12-25 (chat with the maintainer): start with the smallest form, the migration test only, of two files:

- **the data**, run before the migration, in the schema of the previous version;
- **the check**, run after the migration, with the assertions of the SQL tests (`docs/llms-full.txt` §8.3).

A version may have several tests, one per data case.

```sql
-- the data
insert into dbo.Person (PersonId, Name, Phone, IsActive)
values (1, 'Ann', '111', 1), (2, 'Bob', null, 1), (3, 'Eve', '333', 0);
```

```sql
-- the check
select PersonId, Phone from dbo.PersonPhones;
select 'rows-unordered' as assert;
select * from (values (1, '111'), (3, '333')) v (PersonId, Phone);
```

This test finds two mistakes of the example: the migration fails on the null phone of Bob, and with that fixed the row of Eve is missing.

Not in this task, each can come later:
- a breaking test: data → migration → breaking → check, for what the breaking script does to the data;
- a setting that switches off the foreign keys for the migration tests. Until then the data file fills the referenced tables, or switches the keys off itself, as `setup.test.sql` does (`docs/unit-testing/index.md`, "Replacing dependencies").

What such a test does not show, for the docs: data that nobody thought of (a run on a copy of production is still worth it for a complex move), the time a migration takes and the locks it holds on a large table.

## Variant A: a test per data case, rolled back
Versions are deployed one by one, because the tests of version 5 need the database at version 4:

```
database at version 4
test 1:  begin → data → migration 5 → check → rollback
test 2:  begin → data → migration 5 → check → rollback
migration 5                              (for good, on a database without test data)
```

Decided:
- 2026-11-02: the test data never reaches another test or the next version; each test is rolled back.
- 2026-11-02: migration tests run in a mode of their own, never in a production deployment.
- 2026-11-02: separate tests, not one test that chains all steps: a later step would run on whatever the earlier steps left, not on data prepared for it.
- 2026-11-02: a test is two files, the data and the check, as `setup.test.sql` and a SQL test are.
- 2026-12-25: the data is prepared before the migration, in the old schema. After it, the test would be a SQL test with `setup.test.sql`.

## Variant B: a line of test data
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
- It takes back two decisions of 2026-11-02 (variant A): the data does reach the next version, and the versions are one chain. The reason was that a later step runs on what the earlier steps left, not on data prepared for it. Here the data for migration 9 goes to `008.<name>.sql`, but the older rows are there too.

In both variants the code objects do not exist yet when the migrations run, so a trigger of `Code/` does not fire during the move, and in production the one of the previous release does. Reference data that `AfterDeploy/` fills is not there either. For the docs, with the limits under "Scope".

What it does to the questions below: `None`, the place of the files and how they run are answered by the design. The breaking scripts of the earlier versions have not run when a migration runs, as in the test deployments of today, so a migration that reads a column dropped by an earlier release is still not found.

Open in variant B:
- [ ] The pass with the data: a part of `[SqlDeployFact]` (nobody forgets to add it), or a test that the project adds itself?
- [ ] One failed check fails the one case of `[SqlDeployFact]`, and the message names the files. Enough, or a test case per check?
- [ ] `IDbLiveFixtureBuilder.GetBuilderAsync` is documented as "called once per fixture"; the second pass calls it twice.

## Open questions
To answer before the work starts:
- [ ] **Variant A or variant B?**
- [ ] **Migrations without a transaction** (`TransactionWrapLevel: None`). They cannot run inside the transaction of a test (`create index concurrently`, `alter database`, a `do` block with `commit`), and large data moves are often written this way: the docs recommend it (§18.7). Skipping them would leave out much of what this task is for.
  - (a) Such a test gets a temporary database of its own: deployed up to the previous version, dropped after the test. Two mechanisms.
  - (b) Every migration test gets a database of its own. One mechanism, and the transactions commit as in production; but every test deploys all earlier versions, which is slow with hundreds of them. PostgreSQL `create database ... template` or a SQL Server backup may make it cheap (not verified).
  - Proposal: (a).
- [ ] **Where the files are and how they are named.** Not next to the migration: `005.migration.test.sql` is today a second migration of version 5 (`DuplicateMigrationItemException`), and `005.test.sql` is a migration named `test`, so a new type token would be a breaking change of the grammar (§5.1). Not in `Tests/` either: every `.sql` file there is a SQL test. Proposal: a project folder of its own with a folder per data case, `MigrationTests/005/null-phone/data.sql` and `check.sql`. The name of the folder in `settings.json`, like the other folders?
- [ ] **How they run**: test cases of their own, as `[SqlFact]`, or inside `[SqlDeployFact]`? Proposal: cases of their own, so the test run shows which data case failed.
  - The cases share one database that moves from version to version, but a test framework does not run them in the order of the versions. One way: the fixture runs all of them during its deployment and keeps the results, and each case reports its own.
  - With one test chosen by a filter, does everything up to its version run?
- [ ] **Have the breaking scripts of the earlier versions run when version 5 is tested?** Production has both states. When the versions were in different releases, `004.breaking.sql` has run, and a migration 5 that reads a column it dropped fails; no test finds that today, because on a new database all migrations run before the first breaking script. When both versions are in one release, it has not run, and such a migration is right. DbLive does not know the releases. A setting, both states, or one of them?

Can be answered while working:
- [ ] Do BeforeDeploy scripts run before the first version? A migration may use what they create.
- [ ] A failed test: is the version still applied and the next versions tested, or does the run stop? Proposal: it goes on, so one run shows every failure.
- [ ] A test for a version that the project does not have is an error?
- [ ] A test may be edited after its migration was applied: no checksum, no row in the `dblive` tables. A production deployment ignores the folder, but the check for files outside the project folders (§4) must accept it.
- [ ] PostgreSQL: `alter table` on a table with pending deferred constraint checks fails ("cannot ALTER TABLE ... because it has pending trigger events"). When does a data file cause it, and what does the message say to do?

## Plan
- [ ] The questions "before the work starts" answered by the maintainer
- [ ] Verify the mechanism on both engines: data, a migration with `GO` batches and the check in one transaction, the rollback restores data and schema; the way chosen for `TransactionWrapLevel: None`
- [ ] The project reads the files: discovery, naming errors, the settings
- [ ] Deployment up to a version, internal: `DeployParameters` has no such option
- [ ] The core without a test framework in `DbLive.Testing`, then `DbLive.xunit.v3` and the MSTest recipe
- [ ] The failure message names the test, the version and the step: the data, the migration or the check
- [ ] A migration test in the demo of each engine

## Docs to update
- `docs/llms-full.txt`: §4 (folder), §8 (new section), §9 (setting), §11.6, §13, §17 (errors), §18.7 and §18.5 (a data move has a migration test), §18.12 (MSTest), §19 (the limitation of 0099-05 removed)
- `docs/llms.txt`
- `docs/unit-testing/index.md` or a new page next to `deployment-tests.md`; `docs/deployment/migrations.md`; `docs/project/structure.md`, `docs/project/configuration.md`
- `README.md`, `docs/index.md`: the block of 0099-05 can promise the check of data moves

## Done when
- [ ] Migration tests on SQL Server and PostgreSQL, with unit and integration tests
- [ ] The example above: both mistakes fail the test, the corrected migration passes
- [ ] A migration with `TransactionWrapLevel: None` can be tested
- [ ] `[SqlFact]`, `[SqlDeployFact]` and a production deployment do the same as before
- [ ] Docs updated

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
- 2026-12-25: for (b) of the question about `TransactionWrapLevel: None`, a database per test: such a test is needed only until its migration is applied to every database, because an applied migration does not change. So a project has a few of them at a time, and the time of a deployment per test matters less (not measured).
- Prior art: Sqitch has a `verify` script per change, run after the deployment. It has no test data.
- For the later parts, from the idea (not verified):
  - Foreign keys off for the whole test, migration included: switching them back on before the migration checks the fake rows and fails. Then cascade actions do not run, and a migration that adds a foreign key fails on fake rows, so such a test needs the keys on.
  - SQL Server: `alter table ... nocheck constraint all` switches off foreign keys and check constraints and is transactional. PostgreSQL: `session_replication_role = replica` needs a superuser and also switches off ordinary triggers, the sync triggers of an expand/contract migration included; `alter table ... disable trigger all` needs a superuser too. Dropping the keys in the test transaction needs only the owner of the table, but a migration that drops or changes such a key by name fails.

## See also
- `done/0099-08-rerun-deadlocked-tests.md`, `done/0099-08-01-tests-see-objects-of-other-tests.md`: schema changes inside the rolled-back transaction of a test
- `ideas/migration-breaking-change-check.md`: deploys the versions one by one too, with a schema snapshot after each
