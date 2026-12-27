---
type: chore
priority: medium
created: 2026-12-27
closed: 2026-12-27
---
# Tasks and ideas only in files, GitHub Issues only for reports of users

## Release note
None. How the repository keeps its tasks, and the links in the release notes.

## Problem
Work was kept in two places: tasks and ideas in `tasks/`, and older plans in GitHub Issues, which the maintainer hardly used. Nine issues were open: one was done already (#97), one had a task file (#99), the other seven had no file in `tasks/`.

GitHub gave the numbers of the tasks, and everything found during a task was numbered under it. 187 closed tasks are under `0096`, "Documentation", most of them not about documentation. The release notes linked each note to the issue of the top-level task: all 112 links of 2.0.0 lead to #96.

## Decisions
Maintainer, 2026-12-27 (chat):
- Tasks and ideas are only in files. GitHub Issues stay turned on for reports of users of the packages.
- Tasks get numbers of their own, from `1000` on, so they are not confused with the numbers of issues and pull requests (the last pull request was #100). Old files keep their names.
- A task found while working on another one gets the next free number. Only a part of a task goes under its number.
- A release note links to the task file at the tag of the release.
- The docs do not promise SQLite and MySQL: they are ideas, not planned.
- An issue of a user becomes a task file with `issue:` in the front matter, and is closed when the release is out.

## Done when
- [x] The rules in `tasks/README.md` and `AGENTS.md`
- [x] `release-notes.cs` links to the task files; `Development.md` says so
- [x] The open issues that are still worth something are files (the table below)
- [x] `README.md`, `docs/features/index.md` and `docs/llms-full.txt` §19 do not say that SQLite and MySQL are planned
- [x] The files are on GitHub, and the nine issues are closed with the comments below

## Closed issues
Each got a comment with a link to its file at a commit (`https://github.com/zacoders/DbLive/blob/<commit>/tasks/...`): a link to a branch breaks when the branch is deleted or the file moves.

| Issue | File | Close as |
| --- | --- | --- |
| #4 Cleanup Old Code Objects After Code Deployment | `rejected/drop-code-objects-removed-from-project.md` | not planned |
| #31 Support Variables | `ideas/variables-in-scripts.md` | not planned |
| #35 Create a console app to deploy the Projects | `ideas/command-line-tool-and-docker-image.md` | not planned |
| #36 Docker container to deploy SQL Project | `ideas/command-line-tool-and-docker-image.md` | not planned |
| #57 Show SQL Script Warnings in Output | `ideas/server-messages-in-deployment-log.md` | not planned |
| #81 Support for SQLite | `ideas/sqlite-provider.md` | not planned |
| #82 Support MySql | `ideas/mysql-provider.md` | not planned |
| #97 Migrate to xunit v3 | `done/0099-06-02-xunit-v3.md`, `done/0099-14-test-projects-on-xunit-v3.md`, `done/0099-15-remove-dblive-xunit.md` | completed |
| #99 Unit Testing Improvements | `0099-unit-testing-improvements.md` | not planned; the work goes on in the file |

## Notes
- GitHub knows two reasons for a closed issue, "completed" and "not planned". For the ideas and #99 the comment says that the issue moved to a file, not that it was turned down.
- Turning Issues off was considered and dropped: it would break the 112 links in the release notes of 2.0.0 and the link to #71 in `docs/features/project-id.md`, and users would have no place to report a bug.
- Release notes, verified on 2026-12-27 on the tasks closed since 2.0.0: the 25 listed notes have a link each, every linked file exists, and the rest of the text is the same as before.
- `tasks/done/XXXX-195-recipe-drop-old-versions-by-name.md` never got its number. Its note is `None.`, so it is not in the release notes; without a number a link would show the file name.

## Result
- `tasks/README.md`, `AGENTS.md`: tasks have their own numbers from `1000` on, a task found during another one gets the next free number, GitHub Issues are the inbox of users.
- `.github/scripts/release-notes/`: a note links to its task file at the tag of the release instead of the issue.
- Five new ideas and one rejected idea from the open issues. The docs no longer say that SQLite and MySQL are planned.
- 2026-12-27: the nine issues are closed, each with a comment that links to its file at commit `4804a79`. No open issue is left.
