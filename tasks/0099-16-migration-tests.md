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

## Direction: every test in a database of its own
The main direction for now (2026-12-27, maintainer), not a final decision. The other designs are in Notes, "Other variants considered".

```
for each test of version 7:
    new database → migrations 1-6 → breaking scripts 1-6 → data → migration 7 → check → drop the database
```

Decided:
- 2026-11-02: the test data never reaches another test or the next version.
- 2026-11-02: migration tests run in a mode of their own, never in a production deployment.
- 2026-11-02: separate tests, not one test that chains all steps: a later step would run on whatever the earlier steps left, not on data prepared for it.
- 2026-11-02: a test is two files, the data and the check, as `setup.test.sql` and a SQL test are.
- 2026-12-25: the data is prepared before the migration, in the old schema. After it, the test would be a SQL test with `setup.test.sql`.
- 2026-12-27: every migration test is a test case of its own in the test run, as a SQL test is with `[SqlFact]`.
- 2026-12-27: a migration test is needed for one iteration, until its migration is in production, and is turned off then. So a project has a few of them at a time, and their time does not add up.
- 2026-12-27: the breaking scripts of all earlier versions have run when the migration is tested, and the test runs once, in this state only. Why: "The breaking scripts of the earlier versions" below.

How it works (proposal):
- **Two deployments, as in production**: one up to the version before 7, with the breaking scripts, then the data in a transaction of its own, committed, then one up to 7, without its breaking script. The check runs as a SQL test does.
- **A deployment up to a version** is internal and runs BeforeDeploy scripts, migrations and their breaking scripts only:
  - AfterDeploy scripts must be skipped in it: today they run in every deployment, also with all flags of `DeployParameters` off, and they may need the code or the tables of a later version;
  - the code is not deployed, so the check before the breaking phase that every code file is deployed (`CodeNotDeployedException`) and the breaking scripts of `Code/` are skipped too.
- **Test cases**: discovery makes one per data case, as `SqlFactDiscoverer` does for the SQL tests. They share the server or the container, not a database, so each runs alone, in any order, also when a filter chose only that one.
- **Turned off** = the files of the test are deleted, once every production database has the migration; git keeps them. No flag for it. A test that stays does not break, because its check runs right after its own migration and an applied migration does not change; it only takes time. In a test class of their own the migration tests can be left out by a filter.

Why this one:
- One mechanism, the same on both engines: the data and the migration commit as in production, `TransactionWrapLevel: None` included.
- No limits of a transaction or of a snapshot: a value added to a PostgreSQL enum can be used in the check, In-Memory OLTP needs nothing special.
- The time of a deployment per test is small (measured, Notes): on SQL Server about 1 s with 10 migrations and 6 s with 300, on PostgreSQL 0.3 s and 3 s. If it is ever too slow, the snapshot of variant C can come behind it without a change of the files.

Limits, for the docs with those under "Scope":
- Every other migration still runs on empty tables. A `not null` column without a default is found only when its migration has a test. Such a mistake stops the release, it does not lose data without an error as the example does.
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

## Open questions
To answer before the work starts:
- [ ] **Where the files are and how they are named.** Not next to the migration: `005.migration.test.sql` is today a second migration of version 5 (`DuplicateMigrationItemException`), and `005.test.sql` is a migration named `test`, so a new type token would be a breaking change of the grammar (§5.1). Not in `Tests/` either: every `.sql` file there is a SQL test. Proposal: a project folder of its own with a folder per data case, `MigrationTests/005/null-phone/data.sql` and `check.sql`. The name of the folder in `settings.json`, like the other folders?
- [x] **Have the breaking scripts of the earlier versions run when a version is tested?** Yes, all of them, in one run (2026-12-27): "The breaking scripts of the earlier versions" above.

Can be answered while working:
- [ ] The name of the attribute, and where it takes the fixture builder from? `[SqlFact]` takes the project from the `IClassFixture<T>` of the class, whose fixture deploys one database for all tests of the class; a migration test needs only the builder.
- [ ] BeforeDeploy scripts run in both deployments of a test, as in production? Proposal: yes, a migration may use what they create.
- [ ] A test for a version that the project does not have is an error?
- [ ] A test may be edited after its migration was applied: no checksum, no row in the `dblive` tables. A production deployment ignores the folder, but the check for files outside the project folders (§4) must accept it.

## Plan
- [ ] The questions "before the work starts" answered by the maintainer
- [ ] The project reads the files: discovery, naming errors, the settings
- [ ] Deployment up to a version, internal: `DeployParameters` has no such option; the migrations, then their breaking scripts, without the code and AfterDeploy
- [ ] The core without a test framework in `DbLive.Testing`: one call runs one test, from the new database to its drop
- [ ] `DbLive.xunit.v3`: a test case per data case; the MSTest recipe
- [ ] The failure message names the test, the version and the step: the deployment before it, the data, the migration or the check
- [ ] A migration test in the demo of each engine. `DemoMSSQL` has a migration for it: 007 moves the phones to `PersonPhones`, its breaking script drops the column, and no test checks the move

## Docs to update
- `docs/llms-full.txt`: §4 (folder), §8 (new section), §9 (setting), §11.6, §13, §17 (errors), §18.7 and §18.5 (a data move has a migration test), §18.12 (MSTest), §19 (the limitation of 0099-05 removed)
- `docs/llms-full.txt` §5.5 and `docs/deployment/breaking-changes.md`: the rule that a migration works with and without the breaking scripts of the earlier versions; a drop of what it reads goes to its own breaking script
- `docs/llms.txt`
- `docs/unit-testing/index.md` or a new page next to `deployment-tests.md`; `docs/deployment/migrations.md`; `docs/project/structure.md`, `docs/project/configuration.md`
- `README.md`, `docs/index.md`: the block of 0099-05 can promise the check of data moves

## Done when
- [ ] Migration tests on SQL Server and PostgreSQL, with unit and integration tests
- [ ] Every migration test is a test case of its own, and one of them can run alone
- [ ] The example above: both mistakes fail the test, the corrected migration passes
- [ ] A migration that reads a column dropped by the breaking script of an earlier version fails its test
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
- Prior art: Sqitch has a `verify` script per change, run after the deployment. It has no test data.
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

### Other variants considered
Not rejected: the direction above is the main one for now.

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

## See also
- `done/0099-08-rerun-deadlocked-tests.md`, `done/0099-08-01-tests-see-objects-of-other-tests.md`: schema changes inside the rolled-back transaction of a test
- `ideas/migration-breaking-change-check.md`: also needs a deployment up to a version, with a schema snapshot after each
