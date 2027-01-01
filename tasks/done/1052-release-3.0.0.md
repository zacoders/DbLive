---
type: chore
priority: high
created: 2027-01-01
closed: 2027-01-01
---
# Release 3.0.0

## Release note
None.

## Goal
The branch `more-test-frameworks` is on `main` and released as 3.0.0: the packages on nuget.org, the Docker image on `ghcr.io`, the GitHub Release, the docs.

How a release works: "Releases" in [Development.md](../../Development.md). This file has the steps of 3.0.0 only.

The task closes in the last commit before the merge: closed after it, it would be a release of its own (`rejected/0096-49-...`, `done/0096-102-...`). So the steps after the merge are a list to follow, without checkboxes.

## Before the pull request
- [x] The checks of CI pass locally, see Notes
- [x] 1051 is fixed
- [x] The code changed since the last code review (1020, 2026-12-29) is reviewed: `src/DbLive.Console`, `MsSqlDA`, the image in `cicd.yml`
- [x] The findings of the review below are answered, and what must be fixed before the release is fixed: 1053, 1054
- [x] The API key of nuget.org is valid and may push **new** packages: `DbLive.xunit.v3` is published for the first time. The key was regenerated on 2027-01-01 and is valid for 30 days, so merge before 2027-01-31 or regenerate it again. nuget.org gives no key for longer since August 2026. The key before it published three new packages with 2.0.0, and a regenerated key keeps its permissions
- [x] The Highlights of 3.0 are written under "Highlights" below, as in the [notes of 2.0.0](https://github.com/zacoders/DbLive/releases/tag/2.0.0): what is new, and the usual steps of an upgrade. The notes built from the tasks have 14 breaking changes, too many to begin with
- [x] The description of the GitHub repository no longer says "safe rollback", and the line about it is removed from "After a release" in Development.md. It is left from 2.0 and does not need the release

### Findings of the review of 2027-01-01
All but the last one are verified in the image. Nothing was found in the library.

- [x] Fix before the release? Maintainer, 2027-01-01: yes, 1053. **A part of the password is in the output.** `postgresql://user:p@ss?secret@host:5432/db`, an `@` and a `?` that are not percent-encoded, gives `The parameter 'secret@host:5432/db' of the URI in DBLIVE_CONNECTION is not supported.` `docs/docker.md` says that the tool never writes the connection string to the output. The check in `PostgreSqlUri.ToConnectionString` finds an `@` left over only when the URI has no user. Proposal: yes; an `@` in the path or the query is an invalid URI.
- [x] Fix before the release? Maintainer, 2027-01-01: yes, 1054. **A stack trace and exit code 139 instead of 2** in two cases. Proposal: yes, both are a few lines, and the exit codes are a public interface from 3.0.0 on.
  - The user of the container may not read the scripts folder, for example a folder with the mode 0700 on Linux: `UnauthorizedAccessException` in `CommandLineTool.GetProject`.
  - A keyword that `SqlClient` knows and does not support, `Network Library`, `Connection Reset`, `Context Connection`: `NotSupportedException` or `InvalidOperationException` in `MsSqlProvider.ReadConnectionString`.
- [x] Fix before the release? Maintainer, 2027-01-01: no, 1055 after it. Since then 1055 is done, before the release. **The image tags `3` and `3.0` can go back to an older release**: `cicd.yml` has no `concurrency`, so after two merges close to each other the run that ends last sets them. Read in the code, not verified. Proposal: no, a task after the release; it needs two merges within one run.

## The pull request
- [x] The branch is pushed, and a pull request to `main` is open: #101. Its title starts with `BREAKING CHANGE:`, for example `BREAKING CHANGE: SQL tests in any test framework, Docker image, .NET 10`
- [x] "Build > Test > Publish" is green, on the second attempt, see Notes. It is the first run of CI for this branch: on Linux, with fewer cores, and with the steps of the image. The run starts at once: GitHub accepts the `concurrency` of `cicd.yml`, and runs of pull requests do not wait for each other (1055)
- [x] "Release notes" is green, and its summary says that the merge releases **3.0.0**. The notes are read once as a user reads them
- [x] This task is closed in the last commit, with the release note `None.`

## The merge and after it
1. Wait until both checks are green on the last commit, the one that closes this task. Merge with a merge commit, and watch the run of CICD on `main`. Merge nothing else before it is green.
2. If the run fails, see below.
3. Make the package `dblive` on GitHub public: Packages → `dblive` → Package settings → Change visibility. Until then the page [Docker](../../docs/docker.md) of the site tells users to pull an image they cannot get, so do it first.
4. Put the Highlights above the notes of the GitHub Release, and the full list in `<details>`, as in 2.0.0.
5. Deprecate `DbLive.xunit` on nuget.org: all versions, reason Legacy, alternative `DbLive.xunit.v3`.
6. Go through the rest of "After a release" in Development.md.
7. Try it as a new user does, once nuget.org lists the packages: `dotnet new install DbLive.Templates`, `dotnet new dblive`, `dotnet test`; `docker run --rm ghcr.io/zacoders/dblive:3 --help`.
8. In the next branch remove the lines "After the release of 3.0 only" from Development.md.

A problem found here is a task of its own and ships with the next release.

### If the run on `main` fails
The release of 2.0.0 took eight attempts in two runs. What failed there, and what to do:

- **Test.** Two tests of `MsSqlDADropDbTests` were flaky (fixed in 0096-194). Nothing is published yet: run the failed job again. The same when all tests of a project fail with `ContainerNotRunningException`: SQL Server crashed at its start, see Notes.
- **Publish packages**, `403 The specified API key has expired`. Update the secret, run the failed job again. The image is published already and is pushed again; `--skip-duplicate` skips the packages that are on nuget.org.
- **A fix needs another merge.** GitVersion then gives 3.0.1, also when 3.0.0 was never published: it counts the merges. Release 3.0.1 then, and do not create the tag 3.0.0 by hand. That was done for 2.0.0: the step "Create git tag" failed with `tag '2.0.0' already exists`, and the GitHub Release had to be created by hand.
- **Create git tag or a later step.** The packages are published. Do not run the job again, it stops at the tag that exists: push the tag if it is missing, and create the release with `gh release create 3.0.0 --verify-tag --title 3.0.0 --notes-file <file>`. The notes are in the summary of the "Release notes" check.

## Highlights
Approved by the maintainer on 2027-01-01. It goes to the GitHub Release without this line; "How to publish it" is below it.

DbLive 3.0 verifies more of what a change does to your database: the data that a migration moves, the errors that your code must raise, the files that would be deployed under a wrong name. And a project no longer needs .NET to use it. The full list of changes is below, collapsed.

- **Tests for migrations that move data.** Prepare rows in the schema before the migration, and check them after it: `007.setup.test.sql` and `007.phones-moved.test.sql` next to `007.migration.sql`. Until now a wrong `insert ... select` passed every test, because the migrations of a test database run on empty tables. [Migration tests](https://zacoders.github.io/DbLive/unit-testing/migration-tests/)
- **SQL tests that say more.**
  - A test can expect an error: `select 'error' as expect, 'Id must be positive.' as message;`.
  - The simplest test only runs the code: `exec dbo.GetUser @UserId = 1; select 'no-error' as assert;`.
  - `rows-unordered` compares rows in any order.
  - A failed test names every column that differs, with the expected and the actual value, and lists the missing and the extra rows.
  - A test without an assert fails: it checked nothing before.
- **No .NET needed: the Docker image `ghcr.io/zacoders/dblive`.** It deploys and tests a folder of SQL scripts, for an application in any language. [Docker](https://zacoders.github.io/DbLive/docker/)

  ```sh
  docker run --rm -v ./db:/scripts:ro -e DBLIVE_CONNECTION ghcr.io/zacoders/dblive:3 deploy --provider postgresql
  ```
- **Any test framework.** The new package `DbLive.xunit.v3` is for xUnit v3. For another framework the types of `DbLive.Testing` run the SQL tests, with a ready [recipe for MSTest](https://zacoders.github.io/DbLive/unit-testing/#mstest). C# tests can connect to the test database too, for example to check two sessions at the same time.
- **One format of file names, and a wrong name is an error.** `[<version>.][<name>.]<type>.sql`. Before, `008.drop-phone.breaking.sql` was an ordinary migration and dropped the column with the release, and a test named `GetUser.tests.sql` was deployed as code. [File names](https://zacoders.github.io/DbLive/project/structure/#file-names)
- **Your logging.** DbLive logs to `Microsoft.Extensions.Logging`, under the log level filters of your application.
- **Documentation.**
  - [Add DbLive to an existing database](https://zacoders.github.io/DbLive/existing-database/).
  - [Zero-downtime deployment](https://zacoders.github.io/DbLive/deployment/zero-downtime/): the example of a table split is corrected, and the demo project tests it.
  - The reference for AI agents is now [llms.txt](https://zacoders.github.io/DbLive/llms.txt) with a file for each topic.
- **Requirements:** .NET 10 (2.0.0 is the last version for .NET 8 and 9), or Docker; SQL Server 2016 SP1 or later, Azure SQL; PostgreSQL 13 or later. Npgsql 10 and 11.

**Upgrading from 2.0:** most projects need the steps below. "Breaking changes" in the full list has the details and the rarer cases.

1. Set `<TargetFramework>net10.0</TargetFramework>` in the SQL project, its deployer and the test project, and update all DbLive packages together.
2. Replace `DbLive.xunit` with `DbLive.xunit.v3`, and `xunit` with `xunit.v3.mtp-off`; add `<OutputType>Exe</OutputType>`; remove `(TestFixture = typeof(...))` from `[SqlFact]` and `using Xunit.Abstractions;`. [All steps](https://zacoders.github.io/DbLive/unit-testing/#coming-from-dblivexunit-xunit-v2)
3. Does `settings.json` have `TestFilePatterns`? First rename the files that match it to `<name>.test.sql`, then delete the key.
4. Run the tests. `InvalidScriptNamesException` lists all wrong file names at once, each with the right one. An applied migration that you rename does not run again.
5. Run the tests again. The message of a failed test says what to do; usually it has no assert: add `select 'no-error' as assert;` at its end.
6. PostgreSQL: the tests in Docker run on `postgres:19` now; pass the image of your production version to stay on it. A `set search_path` in one migration no longer reaches the next one.
7. Did you copy the table split from the page "Zero-Downtime Deployment"? Its trigger could lose data while both versions of the application run: compare yours with the [new one](https://zacoders.github.io/DbLive/deployment/zero-downtime/#step-1-write-a-backward-compatible-migration).
8. Deploy to a test database before production.

### How to publish it
The body of the GitHub Release, as in 2.0.0: the text above, then the notes built from the tasks, collapsed, then the link to the changelog.

```markdown
<details>
<summary><b>All changes in 3.0.0</b> (breaking changes with upgrade steps, features, fixes)</summary>

(the notes of the release as CI created them, without the last line)

</details>

**Full changelog:** https://github.com/zacoders/DbLive/compare/2.0.0...3.0.0
```

## Done when
- [x] Every step of "Before the pull request" and "The pull request" is ticked

## Notes
Checked locally on 2027-01-01, on the commit 6faef0b:

- All tests of the solution pass: 2054. `DbLive.PostgreSQL.Tests` with Npgsql 11: 196.
- `package-tests.cs`, `image-tests.cs` (`linux/amd64`), `llms-docs.cs` and `mkdocs build --strict` pass. No package has a known vulnerability.
- The oldest servers, which CI does not run: on PostgreSQL 13 and on SQL Server 2017 five tests each fail, because the tests themselves use what only newer servers have (`generate_series`, `json`, `begin atomic`, `idle_session_timeout`, the text of an error). No such SQL in the product.
- One database deployed in turn by the packages of 2.0.0 and of this branch, on both providers: migrations, code and the breaking phase work in both directions. So `MinCompatibleVersion` stays 2.0.0.
- Steps 1 to 5 of "Upgrading from 2.0" in the Highlights, on a project that the template of 2.0.0 created for PostgreSQL, with old file names, `TestFilePatterns` and a test without an assert: after them all its tests pass on the packages of this branch. The test `user-name-is-required.sql` of that template has no assert either, so every project made from it needs step 5.
- `release-notes.cs --check` with a title that starts with `BREAKING CHANGE:`: 3.0.0.

The first run of CI for the pull request, 2027-01-01, on the commit b8ddc8b:

- The first attempt failed in "Test": two containers of SQL Server 2025 crashed two seconds after their start, within 0.1 s of each other (`This program has encountered a fatal error`, the stack is in `samsrv.dll` and `lsass.exe`). All tests of `DbLive.MSSQL.Tests` and `DemoMSSQL.Tests` failed with it, the other 1653 passed.
- The second attempt passed without a change: 2074 tests, those with Npgsql 11, the packages and the image.
- The cause is not known. The runner image differed: `20261214.36.1` in the first attempt, `20261220.41.1` in the second.

## Result
- The branch is ready for the merge: the pull request #101, with both checks green on the commit b8ddc8b. It releases 3.0.0.
- Fixed on the way: 1051, 1053, 1054, 1055. The key of nuget.org is new, and the description of the GitHub repository no longer says "safe rollback".
- Not done when the task was closed: the merge and the steps of "The merge and after it".
