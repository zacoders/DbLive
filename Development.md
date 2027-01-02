# Development

## Tasks
Features, bugs and other work items are Markdown files in [tasks/](tasks/), one file per task; finished ones move to `tasks/done/`, rejected ones to `tasks/rejected/`. See [tasks/README.md](tasks/README.md) for the format and workflow.

## Documentation
The user documentation in `docs/` is published with [Material for MkDocs](https://squidfunk.github.io/mkdocs-material/) to https://zacoders.github.io/DbLive/ by `.github/workflows/docs.yml` with every [release](#releases), so it describes the released version. The site navigation is the `nav:` of `mkdocs.yml`: add a new page there. `docs/llms.txt` and `docs/llms/*.md` are published as they are: they are the reference for AI agents and the source of facts for the pages. MkDocs would make HTML pages of `docs/llms/*.md`, so `mkdocs.yml` excludes the folder and the workflow copies it to the site; a local build does not have it. `docs/llms-full.txt` only sends an agent there: the packages up to 2.0.0 link to it.

Build locally (Python 3; `requirements.txt` keeps MkDocs below 2.0):

```sh
pip install -r requirements.txt
mkdocs serve            # http://127.0.0.1:8000, rebuilds on save
mkdocs build --strict   # what CI runs
```

The workflow builds with `--strict`, also on a push to `main` and on pull requests that change the docs, so a broken link or anchor fails the check.

To correct the site without a release, make the change in a [hotfix branch](#hotfix), start "Publish Docs" on it (Actions → Publish Docs → "Run workflow") and merge it to `main`. Started on `main`, it would publish the docs of changes that are not released yet.

An agent reads `docs/llms.txt` always and opens a file of `docs/llms/` for its task. The shell tool of Claude Code shows only the beginning of an output over 30 000 characters, and WebFetch gives the first 40 000 characters of a page and a summary of the rest (both verified 2026-12-27), so a file has at most 30 000 characters. The sections are numbered across the files, and code and docs refer to them by number: do not renumber them. A new hard rule, or a file that an agent has to open for a new kind of task, goes into `docs/llms.txt`. `dotnet run .github/scripts/llms-docs.cs` checks the length, the references to sections and rules and the lists of the files, also in the workflow; with `-- --fix` it writes the list at the top of every file.

The scripts in `docs/llms/rename-column.md` are copies of migration 008 of DemoMSSQL and of migration 20261231120000 of Demo.PostgreSQL.Chinook, where tests run them. Change the demo project, then run the script above with `-- --fix`: it copies them. Without it the check fails, in the workflow too.

`docs/unit-testing/index.md` includes `Tests/code-compiles.test.sql` of DemoMSSQL (`--8<--`) when the site is built, so there is nothing to copy. So does `docs/deployment/code.md` with `BeforeDeploy/permissions.sql` and `Tests/app_can_change_quantity.sql` of Demo.PostgreSQL.Chinook. A script that is not found fails the build. `docs/llms/database.md` has a copy of `permissions.sql`, and no script compares it: change both.

## Scripts
`.github/scripts/` holds the scripts of CI, .NET file-based apps run with `dotnet run <script>.cs` (.NET 10 SDK). A script file is the outline: it reads the arguments and calls the steps in order. The steps are in the folder of the same name, one file each, included with `#:include`: `release-notes.cs` and `release-notes/`, `package-tests.cs` and `package-tests/`, `image-tests.cs` and `image-tests/`, `public-api.cs` and `public-api/` (`release-notes.cs` includes `public-api/ApiFile.cs` too), `llms-docs.cs` and `llms-docs/`. The comment at the top of a script lists its arguments and its files.

## The public API
The six packages with a C# API (`DbLive`, `DbLive.MSSQL`, `DbLive.PostgreSQL`, `DbLive.xunit.v3`, `DbLive.Testcontainers.MSSQL`, `DbLive.Testcontainers.PostgreSQL`) list their public API in `PublicAPI.Shipped.txt` and `PublicAPI.Unshipped.txt` next to the `.csproj`: one line per public symbol, with its nullable annotations. `Microsoft.CodeAnalysis.PublicApiAnalyzers` compares the files with the code, and `TreatWarningsAsErrors` makes a difference a build error. So a change of the public API does not build until the files say it, and the files show it in the pull request.

- `PublicAPI.Shipped.txt` is the public API of the branch, released or not: the previous release has its own file at its tag. A symbol goes there in the commit that adds it, together with the code and the task file.
- `PublicAPI.Unshipped.txt` is always empty, in a branch as well: only the header `#nullable enable`. `PublicApiFilesTests.Unshipped_files_are_empty` fails `dotnet test` while one has lines; its remarks say why.
- **RS0016**, a public symbol that is not in the files: the code fix of RS0016 in the IDE, or `dotnet format analyzers <project> --diagnostics RS0016 --severity info` for the whole project, writes its line to `PublicAPI.Unshipped.txt`. Then run `dotnet run .github/scripts/public-api.cs`: it moves the lines of every `PublicAPI.Unshipped.txt` to the `PublicAPI.Shipped.txt` next to it, sorted as the code fix sorts them (a `*REMOVED*` line deletes its symbol). Or write the line into `PublicAPI.Shipped.txt` yourself, in that order.
- **RS0017**, a symbol of the files that is gone: delete its line from `PublicAPI.Shipped.txt`. A changed signature is a removed symbol and an added one.

So the diff of `PublicAPI.Shipped.txt` in a commit is the change of the public API of its task: an added line is new API, a deleted or changed line a breaking change.

The "Release notes" check (`release-notes.cs`, see [Release notes](#release-notes)) fails when a `PublicAPI.Unshipped.txt` has lines, and when a line of a `PublicAPI.Shipped.txt` of the previous release is gone and the version is not major: the task that removed it needs `breaking: true`. It does not see one breaking change: a member added to an interface that users implement (`IDbLiveFixtureBuilder`) is an added line, and breaks their implementations.

Every public type and member of the six packages has a doc comment. They set `GenerateDocumentationFile`, so the build writes the `.xml` file that the package carries next to the DLL, for IntelliSense, and checks the comments: with `TreatWarningsAsErrors` a public member without a comment (CS1591), a `cref` that does not resolve (CS1574) and a wrong `<param>` (CS1572, CS1573) are build errors. Write what a user needs at the call: what it does, its default, what is safe in production, the exceptions it throws. An interface implementation takes `/// <inheritdoc/>`. `package-tests.cs` checks that every package has the file.

A type is public only when the docs describe it (Section 11 in `docs/llms/csharp-api.md`, the exceptions of Section 17 in `docs/llms/exceptions.md` and `docs/llms/test-failures.md`, what `docs/versioning.md` covers) or a described type has it in a signature. Everything else is internal, also a class that the dependency injection creates: the class is internal, its constructor public. The same for members: a public type has public only what a user calls or reads. A type that DbLive creates and the user only receives (an exception, a result) has internal constructors and setters, and a public class that the user does not derive from is sealed. The public types are in the namespaces `DbLive`, `DbLive.Testing`, `DbLive.MSSQL`, `DbLive.PostgreSQL` and `DbLive.xunit`, wherever their files are. The provider packages and the test projects see the internals through `InternalsVisibleTo`. `DbLive.xunit.v3` does not: it is built on the public API alone (the types of `DbLive.Testing`), so an adapter for another test framework needs no internals either. Its namespace is `DbLive.xunit`, the one of the package `DbLive.xunit` for xUnit v2 that it replaced in 3.0.0.

## The Docker image
`src/DbLive.Console` is a command-line tool for projects without .NET, with the commands `deploy` and `test` ([docs/docker.md](docs/docker.md)). Users get it only as the Docker image `ghcr.io/zacoders/dblive`; it is not a NuGet package. The commands, the options, the exit codes and `DBLIVE_CONNECTION` are a public interface, covered by [docs/versioning.md](docs/versioning.md). The tool sees the internals of `DbLive` and `DbLive.PostgreSQL`, so what it needs from them does not become public API.

The assembly is not named `dblive`: NuGet compares the names of projects ignoring case, and the restore fails with `Ambiguous project name 'dblive'`.

The tests of the tool are in `src/DbLive.Console.Tests`. `image-tests.cs` runs the image itself on a demo of each provider: the files in it, the libraries, the mount, the exit code. Both start their servers in Docker. Build and test the image locally:

```sh
dotnet publish src/DbLive.Console -c Release -r linux-x64 --no-self-contained -o <folder>/amd64
docker build -t dblive:test -f src/DbLive.Console/Dockerfile <folder>
dotnet run .github/scripts/image-tests.cs -- --image dblive:test
```

On a machine with ARM: `linux-arm64` and `<folder>/arm64`.

- **The base image** is the small one of .NET with ICU, `runtime:10.0-noble-chiseled-extra`. Without ICU `Microsoft.Data.SqlClient` does not open a connection. It has no shell, no package manager and no Kerberos library.
- **Security fixes of the base image** reach the users only with a release: CI publishes the image at no other time. When .NET or Ubuntu fixes a vulnerability that concerns the image and no release is near, close a task that says so in its release note and start a release: the image is built on the new base image.
- **CI** tests the image for `linux/amd64`. The one for `linux/arm64` is only built: it has the same assemblies, and nothing runs in the build.

## DbLive from source
A project that references the DbLive projects with `ProjectReference`, not the packages, does not get `DbLive.props` from NuGet, so its `DbLiveScriptsFolder` embeds nothing. It imports `src/DbLive/buildTransitive/DbLive.props` itself, as `src/Demo/Directory.Build.props` does for the demos.

## Minimum server versions
DbLive supports SQL Server 2016 SP1 and PostgreSQL 13 or later (Section 2 in `docs/llms/project.md`, "Requirements" in `docs/index.md`), and `docs/versioning.md` makes raising them a breaking change. The tests run on SQL Server 2025 and PostgreSQL 19 only, so SQL that needs a newer server passes them: before using a function, catalog view or catalog column in the SQL that DbLive runs (`MsSqlDA`, `PostgreSqlDA`, the schema snapshots, the self-migrations in `src/DbLive.MSSQL/SQL` and `src/DbLive.PostgreSQL/SQL`), check in the documentation of the server which version brought it. Not on SQL Server 2016: `string_agg`, `concat_ws`, `trim`, `translate` (2017), `greatest`, `least`, `generate_series`, `is distinct from` (2022). `MsSqlSchemaSnapshot` builds its lists with `for xml path` and joins optional parts with `concat`.

To run the tests of a provider on an older server, replace the image in `SqlServerIntegrationFixture` or `PostgreSqlFixture` for the run: `mcr.microsoft.com/mssql/server:2017-latest` is the oldest SQL Server image (there is no Linux image of SQL Server 2016), `postgres:13` the oldest supported PostgreSQL.

## Versions of Npgsql
`DbLive.PostgreSQL` references the minimum version of Npgsql, 10.0.1, and works with Npgsql 11 too, which a project references itself or gets from another package. The minimum stays 10 while DbLive supports .NET 10: the provider of EF Core 10 does not work with Npgsql 11, and the one of EF Core 11 needs .NET 11 (`tasks/done/0099-17-02-npgsql-11.md`).

CI runs `DbLive.PostgreSQL.Tests` twice: on the minimum version with the solution, then on Npgsql 11 (the step "Test with Npgsql 11" of `cicd.yml`). Only the test project takes the newer version; `DbLive.PostgreSQL` is compiled against the minimum one, as in the package, so a member that Npgsql removed fails the tests. Locally, with any version:

```sh
dotnet test src/DbLive.PostgreSQL.Tests --artifacts-path <empty folder> -p:NpgsqlTestVersion=11.0.0
```

For a new major version of Npgsql change the version in that step, and Section 2 in `docs/llms/project.md`.

## Releases
A release is started by hand: Actions → CICD → "Run workflow", or `gh workflow run cicd.yml --ref main`. CI (`.github/workflows/cicd.yml`) builds and tests the solution, publishes the seven packages (`DbLive`, `DbLive.MSSQL`, `DbLive.PostgreSQL`, `DbLive.xunit.v3`, `DbLive.Testcontainers.MSSQL`, `DbLive.Testcontainers.PostgreSQL`, and the `dotnet new` template `DbLive.Templates`) to nuget.org and the [Docker image](#the-docker-image) to `ghcr.io`, tags the commit with the version, creates a GitHub Release with the release notes and publishes the site of the [documentation](#documentation). The versioning policy for users is [docs/versioning.md](docs/versioning.md).

A push to `main` and a pull request are only built and tested. A push that changes only `tasks/` starts nothing.

`main` is the working branch, and it can be released at any time:

- **New tasks and small changes** are pushed to `main` directly.
- **A larger change** has a branch of its own and comes to `main` when it is finished, through a pull request, merged with a merge commit.
- **Breaking changes** wait as open tasks, or in the branch `major` while they are being made: with one of them on `main` the next release is a major version.

**A dry run** does everything but publishing: the checkbox "Dry run", or `-f dry_run=true`. It shows the version and the notes in the summary of the run. Use it after a change of the workflow.

Releases go one after another (`concurrency` in `cicd.yml`). So the image tags `3` and `3.0` end on the newest version, and the release notes do not repeat those of the release before. The order does not cover a run that is started again: do not run a failed run again once a newer release is out. That release has its changes already, and the run would set the image tags back to the older version.

### Version
The tasks closed since the previous release decide the version (`VersionBump.cs`). The largest one wins:

| A closed task | Version |
| --- | --- |
| `breaking: true` | major |
| `type: feature` with a release note | minor |
| any other | patch |

The previous release is the highest version among the tags in the history of the released commit. Commit messages and titles of pull requests have no effect. A symbol removed from a `PublicAPI.Shipped.txt` needs a task with `breaking: true` (see [The public API](#the-public-api)). A build that is not a release has the version `0.0.0-ci.<number of the run>` and is published nowhere.

### Release notes
GitHub Releases are the changelog. `.github/scripts/release-notes.cs` builds the notes from the `## Release note` sections of the task files added to `tasks/done/` since the previous release, grouped into Breaking changes (`breaking: true`), Features (`type: feature`), Fixes (`type: bug`) and Other. A note that starts with `None.` leaves its task out. Each note ends with a link to its task file at the tag of the release; the link opens once the release is out, so not in a preview.

Preview the version and the notes of the next release (.NET 10 SDK; tasks moved to `done/` but not committed yet are included, when git tracks the new file):

```sh
dotnet run .github/scripts/release-notes.cs
```

The script fails when a closed task has no `## Release note`, when `MinCompatibleVersion` changed and is not the version of the next release (see [Compatibility of the `dblive` tables](#compatibility-of-the-dblive-tables)), when a `PublicAPI.Unshipped.txt` has lines, and when a public symbol was removed and the version is not major (see [The public API](#the-public-api)). It runs:

- **On a pull request and on a push to `main`**, in the "Release notes" workflow (`.github/workflows/release-notes.yml`), which writes the version and the notes to the summary of the run. A push that changes only `tasks/` does not start it, so a note missing there is found by the next push or by the release.
- **In a release**, before the build, so an error stops the release before anything is published. There it also fails when no closed task has a note for the users: the release would publish the same packages again. A dry run does not fail for that.

### Hotfix
Usually a fix goes to `main` and is released from there, together with the finished changes. When it must go out alone:

1. Make a branch from the tag of the last release: `git switch -c hotfix/<task> 3.1.0`. Fix and close the task there. (3.0.0 is older than this process: a branch from it also needs `git checkout main -- .github`.)
2. Push the branch and start CICD on it instead of `main`.
3. Merge the branch to `main` at once, with a merge commit, so that `main` has the tag. Without it the next release from `main` takes the same version and fails at the step "Create git tag".

Start only from the last release. One from an older version would set the image tag `3` and the site back to that version.

The site can be published from `main` and, once the environment `github-pages` allows it, from a hotfix branch. Allow it once:

```sh
gh api -X POST repos/zacoders/DbLive/environments/github-pages/deployment-branch-policies -f name='hotfix/*'
```

### Compatibility of the `dblive` tables
An older DbLive meets a database that a newer DbLive has deployed when an older build is deployed again: by mistake, or as the rollback of a release that upgraded DbLive. A newer DbLive can store in the `dblive` tables what an older one cannot read or understands differently, so the database keeps the oldest DbLive version that can deploy it, `dblive.version.min_dblive_lib_version`. The self-deployer checks it before any change, and so does `RunAllTestsAsync`: an older DbLive fails with `DatabaseRequiresNewerDbLiveException`. Every deployment writes the `MinCompatibleVersion` of its DbLive there (`src/DbLive/SelfDeployer/DbLiveCompatibility.cs`) and never lowers the stored value. The requirement is compared with the constant, not with the assembly version: that is `0.0.0-placeholder` in a local build and a prerelease on a branch.

Raise `MinCompatibleVersion` to the version of the release in the change after which an older DbLive misreads or miswrites the `dblive` tables:

- a new value of a stored column, or a new meaning of a value or a column: a status, an item type, the format of `relative_path`;
- a dropped or renamed column or table, or converted data that an older DbLive reads differently;
- a new `NOT NULL` column without a default: an older DbLive inserts rows without it.

Do not raise it for a change that the older code does not see: a nullable column, a column with a default, a new table or index.

The change can come with a self-migration or from the C# code alone. `DbLiveTablesSnapshotTests` (`src/DbLive.Tests/SelfDeployer`) fails on a new or changed self-migration of either provider and on a new value of an enum stored in the `dblive` tables; decide, then raise the constant or only update the snapshot. A change of behavior in C# alone is not caught: check a change of `MsSqlDA`, `PostgreSqlDA` and of what they write against the list above.

A change that raises it:

1. Sets `MinCompatibleVersion` to the version of the release; `release-notes.cs` shows it ("The next release is ...").
2. Says in the release note of its task that DbLive versions before this one can no longer deploy a database this version has deployed, and that a rollback of the release is a rollback of the application that keeps the database. The task is not `breaking: true`: an upgrade needs no change on the user's side.
3. Updates the snapshot of `DbLiveTablesSnapshotTests`.

`release-notes.cs` checks the version: when a commit since the previous release changed `MinCompatibleVersion`, it must be the version of the next release. That version can still change: a feature closed after a fix makes 3.1.0 of 3.0.1, and the check fails until the constant is 3.1.0 too. It also catches two branches that raised the constant at the same time: they merge without a conflict, and with a release between them the second one is released with a later version. In a release the check runs before anything is published.

The guard runs in the older DbLive, so a DbLive without it is never protected: DbLive before 2.0.0 does not check the requirement.

### Protected `main`
Two rulesets protect `main`:

- **`main`** (`.github/rulesets/main.json`): changes come through a pull request, with the checks "Build > Test > Publish" and "Release notes" passed and merged with a merge commit. An admin of the repository can bypass it, which is how the maintainer pushes to `main` directly. Required approvals are 0, because the only maintainer cannot approve their own PR; for the same reason the extra approval for unattributed changes is off (GitHub turns it on when the ruleset does not set it).
- **`main history`** (`.github/rulesets/main-history.json`): no force push and no deletion, for anybody. It is a ruleset of its own because a bypass covers all rules of a ruleset.

The tag pushed by CI is not a branch, so the rulesets do not block it.

To apply them, or a changed version: Settings → Rules → Rulesets → New ruleset → Import a ruleset (delete the old one first), or

```sh
gh api -X POST repos/zacoders/DbLive/rulesets --input .github/rulesets/<file>.json       # a new one
gh api -X PUT repos/zacoders/DbLive/rulesets/<id> --input .github/rulesets/<file>.json   # update; ids: gh api repos/zacoders/DbLive/rulesets
```

### Assembly version and symbols
CI builds the solution once in Release with `-p:Version=<version>`, runs the tests on that build and packs it with `--no-build`. The assemblies get AssemblyVersion and FileVersion `Major.Minor.Patch.0` and the informational version `<version>+<commit sha>`. Every package with an assembly gets a symbols package (`.snupkg`, with Source Link to GitHub), pushed to nuget.org together with the `.nupkg`; `DbLive.Templates` has no assembly and no symbols package (`IncludeSymbols=false` in its `.csproj`). `src/Directory.Build.props` turns on the symbols package and, on GitHub Actions only, `ContinuousIntegrationBuild`. Local builds keep the placeholder version `0.0.0-placeholder` from the `.csproj` files.

### After a release
A few results can be checked only on the published release. Check them by hand after a release; they are not a task, since a task belongs to the release that comes after it is closed. A problem they find is fixed in a task of its own and ships with its release.

- The version is the one the closed tasks need, and the GitHub Release has the notes built from them.
- https://zacoders.github.io/DbLive/ has the docs of the release.
- Every package on nuget.org but `DbLive.Templates` has its symbols package (`.snupkg`).
- `ghcr.io/zacoders/dblive` has the three tags of the version, each for `linux/amd64` and `linux/arm64`: `docker buildx imagetools inspect ghcr.io/zacoders/dblive:<version>`.
- After the first release with the image only: the package is public. GitHub creates it private: Packages → `dblive` → Package settings → Change visibility. Then `docker pull ghcr.io/zacoders/dblive:3` works after `docker logout ghcr.io` (1042).
- NuGet Package Explorer shows Source Link, deterministic build and compiler flags as valid for the published packages.
- The links from `docs/llms.txt` to `raw.githubusercontent.com/zacoders/DbLive/main/` open: they point to `main`, so they work only after the merge.
- After the release of 3.0 only: `https://zacoders.github.io/DbLive/llms.txt` and `llms/code.md`, the longest file, arrive whole with WebFetch of Claude Code, without a summary (1004).
- When releases are started close to each other: their runs go one after another, and a third one does not cancel the second one that waits (1055).
- After the release of 3.0 only: `DbLive.xunit` is deprecated on nuget.org (reason Legacy, all versions), with `DbLive.xunit.v3` as the alternative (0099-15).
