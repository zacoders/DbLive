---
type: bug
priority: low
created: 2027-01-01
---
# The image tags `3` and `3.0` can go back to an older release

## Problem
Found while working on 1052, by the code review of 2027-01-01. Read in the code, not verified.

Every run of CICD on `main` pushes the image with three tags: the version, `3.0` and `3`. Nothing keeps two runs in order, so the run that ends last sets `3` and `3.0`, not the one with the newest version:

- Two pull requests are merged within one run, and the run of the older merge ends last.
- A failed run of an older merge is run again after a newer release.

Users of `ghcr.io/zacoders/dblive:3` then get the older tool, without a message, until the next release. The packages on nuget.org have no such tags.

Maintainer, 2027-01-01: after the release of 3.0.0. Until then merge nothing while a run on `main` is not finished (1052).

## Where
`.github/workflows/cicd.yml`: the step "Publish the image"; the workflow has no `concurrency`.

## Fix
- [ ] Which way?
  1. Push `3` and `3.0` only when the version is the highest one among the tags of the repository. Covers both cases, unless two runs are at this step at the same time.
  2. A `concurrency` group for `main` without `cancel-in-progress`. It does not cover the second case. And as far as is known, GitHub keeps one waiting run in a group and cancels it when the next one comes, so a third merge would cancel the release of the second: check it first.

  Proposal: 1.

## Docs to update
- `Development.md`, "The Docker image"

## Done when
- [ ] A run of an older version does not move `3` and `3.0`
- [ ] Docs updated
