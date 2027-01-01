---
type: chore
priority: high
created: 2027-01-01
---
# Release 3.0.0

## Goal
The branch `more-test-frameworks` is on `main` and released as 3.0.0: the packages on nuget.org, the Docker image on `ghcr.io`, the GitHub Release, the docs.

How a release works: "Releases" in [Development.md](../Development.md). This file has the steps of 3.0.0 only.

The task closes in the last commit before the merge: closed after it, it would be a release of its own (`rejected/0096-49-...`, `done/0096-102-...`). So the steps after the merge are a list to follow, without checkboxes.

## Before the pull request
- [x] The checks of CI pass locally, see Notes
- [x] 1051 is fixed
- [x] The code changed since the last code review (1020, 2026-12-29) is reviewed: `src/DbLive.Console`, `MsSqlDA`, the image in `cicd.yml`
- [x] The findings of the review below are answered, and what must be fixed before the release is fixed: 1053, 1054
- [ ] The API key of nuget.org is valid for some weeks more and may push **new** packages: `DbLive.xunit.v3` is published for the first time. The secret `NUGET_ORG_AUTH_TOKEN` is of 2026-11-26. An expired key stopped the release of 2.0.0
- [ ] The Highlights of 3.0 are written under "Highlights" below, as in the [notes of 2.0.0](https://github.com/zacoders/DbLive/releases/tag/2.0.0): what is new, and the usual steps of an upgrade. The notes built from the tasks have 14 breaking changes, too many to begin with
- [ ] The description of the GitHub repository no longer says "safe rollback", and the line about it is removed from "After a release" in Development.md. It is left from 2.0 and does not need the release

### Findings of the review of 2027-01-01
All but the last one are verified in the image. Nothing was found in the library.

- [x] Fix before the release? Maintainer, 2027-01-01: yes, 1053. **A part of the password is in the output.** `postgresql://user:p@ss?secret@host:5432/db`, an `@` and a `?` that are not percent-encoded, gives `The parameter 'secret@host:5432/db' of the URI in DBLIVE_CONNECTION is not supported.` `docs/docker.md` says that the tool never writes the connection string to the output. The check in `PostgreSqlUri.ToConnectionString` finds an `@` left over only when the URI has no user. Proposal: yes; an `@` in the path or the query is an invalid URI.
- [x] Fix before the release? Maintainer, 2027-01-01: yes, 1054. **A stack trace and exit code 139 instead of 2** in two cases. Proposal: yes, both are a few lines, and the exit codes are a public interface from 3.0.0 on.
  - The user of the container may not read the scripts folder, for example a folder with the mode 0700 on Linux: `UnauthorizedAccessException` in `CommandLineTool.GetProject`.
  - A keyword that `SqlClient` knows and does not support, `Network Library`, `Connection Reset`, `Context Connection`: `NotSupportedException` or `InvalidOperationException` in `MsSqlProvider.ReadConnectionString`.
- [x] Fix before the release? Maintainer, 2027-01-01: no, 1055 after it. **The image tags `3` and `3.0` can go back to an older release**: `cicd.yml` has no `concurrency`, so after two merges close to each other the run that ends last sets them. Read in the code, not verified. Proposal: no, a task after the release; it needs two merges within one run.

## The pull request
- [ ] The branch is pushed, and a pull request to `main` is open. Its title starts with `BREAKING CHANGE:`, for example `BREAKING CHANGE: SQL tests in any test framework, Docker image, .NET 10`
- [ ] "Build > Test > Publish" is green. It is the first run of CI for this branch: on Linux, with fewer cores, and with the steps of the image
- [ ] "Release notes" is green, and its summary says that the merge releases **3.0.0**. The notes are read once as a user reads them
- [ ] This task is closed in the last commit, with the release note `None.`, and both checks are green again

## The merge and after it
1. Merge with a merge commit, and watch the run of CICD on `main`. Merge nothing else before it is green.
2. If the run fails, see below.
3. Make the package `dblive` on GitHub public: Packages → `dblive` → Package settings → Change visibility. Until then the page [Docker](../docs/docker.md) of the site tells users to pull an image they cannot get, so do it first.
4. Put the Highlights above the notes of the GitHub Release, and the full list in `<details>`, as in 2.0.0.
5. Deprecate `DbLive.xunit` on nuget.org: all versions, reason Legacy, alternative `DbLive.xunit.v3`.
6. Go through the rest of "After a release" in Development.md.
7. Try it as a new user does, once nuget.org lists the packages: `dotnet new install DbLive.Templates`, `dotnet new dblive`, `dotnet test`; `docker run --rm ghcr.io/zacoders/dblive:3 --help`.
8. In the next branch remove the lines "After the release of 3.0 only" from Development.md.

A problem found here is a task of its own and ships with the next release.

### If the run on `main` fails
The release of 2.0.0 took eight attempts in two runs. What failed there, and what to do:

- **Test.** Two tests of `MsSqlDADropDbTests` were flaky (fixed in 0096-194). Nothing is published yet: run the failed job again.
- **Publish packages**, `403 The specified API key has expired`. Update the secret, run the failed job again. The image is published already and is pushed again; `--skip-duplicate` skips the packages that are on nuget.org.
- **A fix needs another merge.** GitVersion then gives 3.0.1, also when 3.0.0 was never published: it counts the merges. Release 3.0.1 then, and do not create the tag 3.0.0 by hand. That was done for 2.0.0: the step "Create git tag" failed with `tag '2.0.0' already exists`, and the GitHub Release had to be created by hand.
- **Create git tag or a later step.** The packages are published. Do not run the job again, it stops at the tag that exists: push the tag if it is missing, and create the release with `gh release create 3.0.0 --verify-tag --title 3.0.0 --notes-file <file>`. The notes are in the summary of the "Release notes" check.

## Highlights
To write.

## Done when
- [ ] Every step of "Before the pull request" and "The pull request" is ticked

## Notes
Checked locally on 2027-01-01, on the commit 6faef0b:

- All tests of the solution pass: 2054. `DbLive.PostgreSQL.Tests` with Npgsql 11: 196.
- `package-tests.cs`, `image-tests.cs` (`linux/amd64`), `llms-docs.cs` and `mkdocs build --strict` pass. No package has a known vulnerability.
- The oldest servers, which CI does not run: on PostgreSQL 13 and on SQL Server 2017 five tests each fail, because the tests themselves use what only newer servers have (`generate_series`, `json`, `begin atomic`, `idle_session_timeout`, the text of an error). No such SQL in the product.
- One database deployed in turn by the packages of 2.0.0 and of this branch, on both providers: migrations, code and the breaking phase work in both directions. So `MinCompatibleVersion` stays 2.0.0.
- `release-notes.cs --check` with a title that starts with `BREAKING CHANGE:`: 3.0.0.
