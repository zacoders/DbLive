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

## Design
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

## Open questions
To answer before the work starts:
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
- Prior art: Sqitch has a `verify` script per change, run after the deployment. It has no test data.
- For the later parts, from the idea (not verified):
  - Foreign keys off for the whole test, migration included: switching them back on before the migration checks the fake rows and fails. Then cascade actions do not run, and a migration that adds a foreign key fails on fake rows, so such a test needs the keys on.
  - SQL Server: `alter table ... nocheck constraint all` switches off foreign keys and check constraints and is transactional. PostgreSQL: `session_replication_role = replica` needs a superuser and also switches off ordinary triggers, the sync triggers of an expand/contract migration included; `alter table ... disable trigger all` needs a superuser too. Dropping the keys in the test transaction needs only the owner of the table, but a migration that drops or changes such a key by name fails.

## See also
- `done/0099-08-rerun-deadlocked-tests.md`, `done/0099-08-01-tests-see-objects-of-other-tests.md`: schema changes inside the rolled-back transaction of a test
- `ideas/migration-breaking-change-check.md`: deploys the versions one by one too, with a schema snapshot after each
