---
type: bug
priority: low
created: 2027-01-01
closed: 2027-01-01
---
# The image tags `3` and `3.0` can go back to an older release

## Release note
None. CI only, and the Docker image is new in this release.

## Problem
Found while working on 1052, by the code review of 2027-01-01. Read in the code, not verified.

Nothing keeps two runs of CICD on `main` in order. Two things go wrong when they run at the same time:

- **The image tags.** Every run pushes the image with three tags: the version, `3.0` and `3`. The run that ends last sets `3` and `3.0`, not the one with the newest version. Users of `ghcr.io/zacoders/dblive:3` then get the older tool, without a message, until the next release. The packages on nuget.org have no such tags.
- **The release notes.** `release-notes.cs` takes the tasks closed since the last tag at the start of a run, and the run sets its own tag at the end. A second merge during the first run does not see the tag of the first release, so its notes repeat the tasks of that release.

The tags need the run of the older merge to end after the newer one: 13 successful runs of May and June 2026 took 128 to 151 seconds, so the merges have to be within some 20 seconds of each other. For the notes any merge during the run is enough. Neither has happened so far.

The tags also go back when a failed run of an older merge is run again after a newer release.

Maintainer, 2027-01-01: after the release of 3.0.0. Until then merge nothing while a run on `main` is not finished (1052).

## Where
- `.github/workflows/cicd.yml`: the workflow has no `concurrency`; the steps "Build release notes", "Publish the image", "Create git tag"
- `.github/scripts/release-notes/Git.cs`, `PreviousRelease`: the last tag

## Fix
Maintainer, 2027-01-01: a `concurrency` group with `queue: max`, so that the runs on `main` go one after another.

- [x] Add the group to `cicd.yml`. Only the runs on `main` share it; a run of a pull request gets a group of its own and does not wait:

  ```yaml
  concurrency:
    group: cicd-${{ github.ref == 'refs/heads/main' && 'main' || github.run_id }}
    queue: max
  ```
- [x] Write in `Development.md` that a failed run is not run again once a newer release is out: that release has its changes already. The group does not cover this case.

## Docs to update
- `Development.md`, "Releases": the runs on `main` wait for each other; when not to run a failed run again

## Done when
- [x] `cicd.yml` has the group
- [x] What only runs on GitHub can show is on a list to check: the runs of pull requests in 1052, the order of the runs on `main` in "After a release" of `Development.md`
- [x] Docs updated

## Notes
- The plan was to do it after the release of 3.0.0 (see Problem). It is in `cicd.yml` before the release.
- `queue: max`, from the [documentation of GitHub](https://docs.github.com/en/actions/reference/workflows-and-actions/workflow-syntax), read on 2027-01-01, not tried in a run:
  - Up to 100 runs wait in the group. Without it (`queue: single`, the default) one run waits, and the next one cancels it: a third merge would cancel the release of the second.
  - It cannot be combined with `cancel-in-progress: true`.
  - The runs go in the order in which they started to wait, but GitHub does not guarantee the order.
  - The key is in the [schema of workflows](https://github.com/actions/languageservices/blob/main/workflow-parser/src/workflow-v1.0.json) of GitHub, with the values `single` and `max`, and GitHub uses it in the workflows of `github/docs`. actionlint 1.7.12 reports `unexpected key "queue"`: it does not know the key yet ([issue 654](https://github.com/rhysd/actionlint/issues/654) of actionlint). It finds nothing else in `cicd.yml` (run without shellcheck).
- The run of the pull request shows that GitHub accepts the file. The order of three runs on `main` can be seen only on `main` or in a scratch repository.
- Not chosen: push `3` and `3.0` only when the version is the highest one. It covers a failed run that is run again too, but not the release notes, and it is a script that runs only on `main`. It would have to compare within the line of the tag (`3.0` among `3.0.*`, `3` among `3.*`), or `3` never gets to 3.9.0 when 4.0.0 is out first. And it would have to run after the push of the git tag, on a fresh list of tags, or it does not see a release that runs at the same time.

## Result
- `cicd.yml`: the runs on `main` share one `concurrency` group with `queue: max`; a run of a pull request has a group of its own.
- `Development.md`, "Releases": the order of the runs, and when not to run a failed run again. "After a release": the check of the order.
- Not verified: no run on GitHub has used the group yet.
