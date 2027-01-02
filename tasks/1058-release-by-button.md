---
type: chore
priority: medium
created: 2027-01-01
---
# Release by a button, not by every merge to `main`

A proposal for discussion. Nothing is decided yet, the questions below are for the maintainer.

## Problem
Every merge to `main` is a release. So `main` cannot take anything that is not worth a version:

- **New tasks.** The maintainer creates task files all the time and wants to push them. On `main` a file in `tasks/` alone needs a pull request and publishes all packages again. 1056 and 1057, found during the release of 3.0.0, would make a 3.0.1 in which nothing changed.
- **Changes of CI and of the demo**, for the same reason.
- **Finished work waits in one long branch.** The branch of 3.0.0 had 154 commits before its first run of CI, on the day of the release. That run found the crash of SQL Server (1056).

The maintainer's idea of 2027-01-01: two long branches, `minor` and `major`, and fixes straight to `main`. It groups the changes, but the tasks still have no good place, see Notes.

**This changes a decision.** On 2026-10-31 the maintainer decided to keep "merge to `main` = release", without releases by tag (0096-19). What is different now:
- Tasks are files in the repository only, not GitHub Issues (1000, 2026-12-27), so creating one is a commit.
- `release-notes.cs` and the front matter of the tasks came after that decision. The script knows the version that the closed tasks need, so the title of a pull request is not the only source of it any more.

## Proposal
- **`main` is the working branch.** New tasks and small changes are pushed to it directly. A push runs the tests; a push that changes only `tasks/` runs nothing.
- **A feature has a short branch** and comes to `main` when it is finished, so `main` can be released at any time.
- **A release is started by hand**: Actions → CICD → "Run workflow". It runs all tests, then publishes.
- **The closed tasks decide the version**: major with `breaking: true`, minor with a feature that has a note, patch otherwise. The title of a pull request and the words in commit messages no longer matter.
- **A fix** goes to `main` and is released from there, together with the finished features, if there are any. When it must go out alone: a branch from the tag of the last release, released with the same button, then merged to `main`.
- **`major`** is a branch only while a breaking change is being made. Until then breaking changes wait as open tasks.

## Where
- `.github/workflows/cicd.yml`: the triggers, the steps with `if: github.ref == 'refs/heads/main'`, and every `steps.gitversion.outputs`
- `.github/workflows/docs.yml`: publishes the site on a push to `main`
- `.github/workflows/release-notes.yml`, `.github/scripts/release-notes/VersionBump.cs`, `.github/GitVersion.yml`
- `.github/rulesets/main.json`

## Fix
- [ ] `cicd.yml`: add `workflow_dispatch`, and publish only then. `paths-ignore: tasks/**` for the push only: a pull request without the required check could not be merged.
- [ ] The version comes from `release-notes.cs` (`VersionBump.NeededBy`) instead of GitVersion, which gives every commit on `main` a version of its own in Mainline mode. A build that is not a release needs a version too, for the packages of the tests.
- [ ] The run of a release shows the version and the notes before it publishes, as the "Release notes" check does now.
- [ ] `docs.yml`: publish the site with a release, or it describes what is not released yet. A release that CI creates with `GITHUB_TOKEN` starts no other workflow, so `cicd.yml` has to start it, or publish the site itself.
- [ ] The ruleset: let the maintainer push to `main` without a pull request. No force push and no deletion, as now.
- [ ] The rules in `AGENTS.md` and `Development.md`, see below.

## Questions
- [ ] Release by a button at all, or keep "merge to `main` = release" with a branch `minor`? Proposal: the button.
- [ ] May AI agents push to `main` directly, or only the maintainer? Proposal: tasks and small changes only when the maintainer asks for it, as now with commits.
- [ ] What does a release without a closed task do: fail, or publish a patch with a text from an input of the workflow? Proposal: fail, so that the button never publishes the same packages again.
- [ ] Is a correction of the docs published without a release? Proposal: yes, `docs.yml` gets a button too. On `main` it would also publish the docs of finished features that are not released, so it runs on the tag or on a branch from it.
- [ ] `docs/llms.txt` and the pages with links to the demo point to `main`, which then has changes that are not released. Leave it, or link to the tag of the release? Proposal: leave it, until it misleads somebody.

## Docs to update
- `Development.md`: "Releases", "Version", "Release notes", "Protected `main`", "After a release"; the text about `PublicAPI.Shipped.txt` ("every merge to `main` is a release")
- `AGENTS.md`: "Commits and pull requests", and where a new task goes
- `tasks/README.md`: the branch for a task
- `docs/versioning.md`: "Every merge to `main` is a release"

## Done when
- [ ] The questions are answered
- [ ] A push to `main` publishes nothing, and one that changes only `tasks/` starts no run
- [ ] A release started by hand publishes the packages, the image, the tag, the GitHub Release and the site, under the version that the tasks need
- [ ] Docs updated

## Notes
- **The change can reach `main` without a release**: a push runs the workflow of the pushed commit, and that one publishes nothing any more. Read in the documentation of GitHub from memory, not tried.
- **The risk**: the way to a release changes, and only the next release tests all of it. A mode of the button that does everything but publish would test most of it before.
- **A release from a branch of a tag** needs care:
  - Its tag must reach `main` with the merge. Otherwise the next release from `main` starts from the older tag: it takes the same version again and repeats the notes.
  - After 3.1.0 is out, a 3.0.1 would move the image tag `3` back to the older version (the problem of 1055).
- **The alternative: `minor` as the working branch**, and `main` only for releases, as now. It works today without any change of CI:
  - All tasks are created in `minor`. A number taken in two branches is taken twice.
  - After each release: merge `main` into `minor`, and `minor` into `major`.
  - A draft pull request from `minor` to `main` has to stay open, because CI runs only on pull requests to `main`.
  - A task that is closed by a fix in `main` has to be deleted in `minor` at once. Verified in a scratch repository, 2027-01-01: when `minor` keeps its copy, the merge of `main` has no conflict and leaves both files, the open one in `tasks/` and the closed one in `tasks/done/`.
