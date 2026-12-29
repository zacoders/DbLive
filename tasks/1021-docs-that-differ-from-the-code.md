---
type: docs
priority: low
created: 2026-12-29
---
# Docs: small differences from the code, found by the check of 2026-12-29

## Problem
All pages under `docs/`, the READMEs and the reference for AI agents were compared with the code. The large difference is a task of its own, 1019. These are the small ones, each checked in the code or by an experiment.

1. **The order of `[SqlFact]` tests.** The docs say that the tests of the migrations run after the others, and that `[SqlFact]` runs the tests by relative path. xUnit v3 decides the order, and nothing in `DbLive.xunit.v3` sets one. In a run of `DemoMSSQL.Tests` (22 passed) the tests of `Migrations`, `Code` and `Tests` were mixed (verified). `RunAllTestsAsync` runs all files of `Tests` first, then those of `Code`, each by relative path; `running-tests.txt` says only "by relative path". No result changes: every test has its own transaction or database.
2. **`docs/versioning.md` leaves out public types.** It says "Every public type of the packages is in this list; the rest is internal". `DbLiveTestDatabase`, `DbLiveSqlTests`, `DbLiveDeploymentTest` and `SqlTestInfo` are public and not in it, and the docs tell users of other test frameworks to build on them.
3. **`pg_dump` with the connection string of `Program.cs`.** "Add DbLive to an Existing Database", step 6, sends the reader to `Program.cs` for the connection string. That one is for Npgsql, and `pg_dump` rejects it: `invalid connection option "Host"` (verified). `host=localhost dbname=mydb user=postgres` works (verified).
4. **`007.phones.up.sql`.** `docs/project/structure.md` gives `007.phones.sql` as the right name. The message of DbLive and `files-and-settings.txt` give `007.phones-up.sql`.
5. **Two exceptions are not in `exceptions.txt`.** `llms.txt` says to open it when "a deployment or the start of a test run fails with an exception". `MigrationTestFilesException` fails every deployment of a project with a wrong set of test files, `DatabaseNotDeployedException` the start of `RunAllTestsAsync`. Both are only in `test-failures.txt`.
6. **The properties of the exceptions are not in `csharp-api.txt`**, where `llms.txt` says they are. They are in `exceptions.txt`, `test-failures.txt` and `running-tests.txt`; `ScriptsNotEmbeddedException.AssemblyName` is nowhere.
7. **`"ProjectId": "billing-prod"`** in the example of `files-and-settings.txt` looks like the name of an environment. The ID is the same in every environment (Section 14).
8. **DbLive from source.** A project that refers to the DbLive projects with `ProjectReference` does not get `DbLive.props` from NuGet and must import `src/DbLive/buildTransitive/DbLive.props` itself, as `src/Demo/Directory.Build.props` does. The old `llms-full.txt` said so, and it was lost when the file was split (1004). It concerns only who works on DbLive.

## Where
1. `docs/unit-testing/migration-tests.md:56`, `docs/unit-testing/index.md:674`, `docs/llms/test-frameworks.txt:68`, `docs/llms/running-tests.txt:195`
2. `docs/versioning.md:20`, `:29`; the types: `src/DbLive/PublicAPI.Shipped.txt:86-88`, `:96`
3. `docs/existing-database.md:181`, `:194`; `docs/llms/project.txt:180`
4. `docs/project/structure.md:90`; `docs/llms/files-and-settings.txt:75`
5. `docs/llms/exceptions.txt`; `docs/llms/test-failures.txt`; `docs/llms.txt:109`
6. `docs/llms.txt:107`; `docs/llms/csharp-api.txt`
7. `docs/llms/files-and-settings.txt:138`
8. `Development.md`

## Fix
1. Say that the tests of the migrations are test cases too and that the order is not fixed; for `RunAllTestsAsync`, `Tests` before `Code`. No order in the code: no test may depend on another one.
2. Add the four types to the "Testing" bullet.
3. Show the string that `pg_dump` takes, next to the command and in `project.txt`.
4. `007.phones-up.sql` in `structure.md`, as the message says.
5. A row for each in `exceptions.txt`, or one line there that sends to `test-failures.txt`.
6. Correct the sentence in `llms.txt`, and add `AssemblyName` to the row of its exception.
7. `"ProjectId": "billing"`.
8. One sentence in `Development.md`.

## Docs to update
The files under "Where".

## Done when
- [ ] The eight points are corrected
- [ ] The checks of the docs in CI pass (`.github/scripts/llms-docs.cs`, `mkdocs build --strict`)

## Notes
- The texts of the messages in `exceptions.txt` and `test-failures.txt` and the defaults of all settings agree with the code (checked with a script and by eye).
- Checked only by reading, not by an experiment: the tables of how values compare in `rows` and which types cannot be read, the behavior of `COMMIT` and `EXECUTE AS` in a test, the PostgreSQL examples of replacing a dependency.
