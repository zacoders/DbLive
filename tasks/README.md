# Tasks

Work items (features, bugs, stories, chores) live here as Markdown files, one file per task. This is the only place for them: GitHub Issues are for reports of users (see [GitHub Issues](#github-issues)). Agents and people read and edit tasks like any other file, and a task changes in the same commit as the code it describes.

- `tasks/` holds open tasks.
- `tasks/done/` holds finished tasks. The folder is the status; there is no status field.
- `tasks/ideas/` holds ideas not decided yet (see [Ideas](#ideas)).
- `tasks/rejected/` holds tasks and ideas the maintainer decided not to do, with the reason (see [Rejected](#rejected)).

## File name and number

A task takes the next free number, from `1000` on: `1000-tasks-without-github-issues.md`. The next free number is the largest top-level number in `tasks/`, `tasks/done/` and `tasks/rejected/` plus one:

```sh
ls tasks tasks/done tasks/rejected | grep -oE '^[1-9][0-9]{3}' | sort -n | tail -1   # the largest number taken
```

A task found while working on another one is a task like any other: it takes the next free number, and its `## Problem` starts with `Found while working on 1003.`

Only a part of a task, split out because the task is too large for one file, takes the number of that task plus its own, two digits: `1003-01-<slug>.md`, the next one `1003-02-<slug>.md`. The task is not done until its parts are closed or rejected.

A number is not a GitHub number. Write `1003`, never `#1003`: GitHub turns `#1003` into a link to an issue or a pull request.

Numbers below `1000` are from the time when a top-level task took the number of its GitHub issue (until 2026-12-27): `0096-documentation.md` was #96. A task found during such a task was numbered under it (`0096-04-...`, after 99 `0096-100-...`), so most tasks under `0096` have nothing to do with documentation. These files keep their names, because other files refer to them.

A new task is pushed to `main` directly: a push that changes only `tasks/` starts no CI and releases nothing. So is a small change with its task. A larger change has a branch, named as the task file without `.md`: `1000-tasks-without-github-issues`.

## Format

| Front matter | Values | Required |
| --- | --- | --- |
| `type` | `feature`, `bug`, `story`, `chore`, `docs` | yes |
| `priority` | `high`, `medium`, `low` | yes |
| `created` | `YYYY-MM-DD` | yes |
| `closed` | `YYYY-MM-DD`, set when the file moves to `done/` | in `done/` |
| `rejected` | `YYYY-MM-DD`, set when the file moves to `rejected/` | in `rejected/` |
| `issue` | the number of the GitHub issue, when a user reported it: `105` | when it applies |
| `breaking` | `true` when an upgrade needs a change on the user's side: a renamed file or setting, a changed call, a test that passed and now fails | when it applies |

Template (a feature or story may use `Goal` / `Plan` instead of `Problem` / `Where` / `Fix`; leave out sections that would be empty, except `## Release note` in a closed task):

```markdown
---
type: bug
priority: medium
created: 2026-10-26
---
# Short title of the problem or goal

## Release note
Written when closing, for users of the packages: what changed, and what they must do to upgrade. `None.` when they see no change.

## Problem
What is wrong or missing, and why it matters. Mark facts confirmed by an experiment as verified.

## Where
`src/DbLive/Project/DbLiveProject.cs:85` and other places involved.

## Fix
Planned approach. Open questions as `- [ ] ...?` items.

## Docs to update
- `docs/llms/<file>.md` §N
- `docs/<page>.md` (section "...")

## Done when
- [ ] Fixed, with a unit test
- [ ] Docs updated

## Notes
Decisions, dead ends and findings, added while working.

## Result
Filled when closing: what changed, decisions taken, commits.
```

GitHub Releases are built from the `## Release note` sections of the tasks closed since the previous release ("Releases" in [Development.md](../Development.md)), so the section is required in every closed task; `None.` is the way to say there is nothing to tell, optionally followed by why (`None. Demo project only.`). The "Release notes" check and the release fail on a closed task without the section. Preview the notes with `dotnet run .github/scripts/release-notes.cs`.

The notes of a release describe the change from the previous release, not the steps between. A task that makes the note of another task closed since the previous release wrong (a setting or type it names is removed or moved, a behavior it describes changed again) corrects that note in the same commit. Search the preview for the names the change touches.

## Workflow

1. **Create.** One task per file. Something found while working on another task gets its own file and its own number. Steps of a single task stay a checklist inside its file.
2. **Work.** Tick checkboxes and add notes under `## Notes` as you go.
3. **Close.** When everything under "Done when" is ticked, write `## Release note` (and `breaking: true` when it applies), correct the notes of earlier tasks of the release that the change makes wrong, fill `## Result`, set `closed:`, and `git mv` the file to `done/` in the same commit as the final change.
4. **Docs.** A change in DbLive behavior updates the reference for AI agents (the section in `docs/llms/`, and `docs/llms.txt` when a hard rule, a file name or a limitation changes) and the matching page under `docs/` in the same commit.
5. **Reject.** A task the maintainer decides not to do moves to `rejected/` (see [Rejected](#rejected)).

Useful queries:

```sh
ls tasks                              # open tasks
grep -l "type: bug" tasks/*.md        # open bugs
grep -l "priority: high" tasks/*.md   # open high-priority tasks
grep -rl "working on 1003" tasks      # what was found while working on 1003
ls tasks/rejected                     # what was decided not to do, and why
```

## Ideas

An idea is something worth thinking about later, not decided and not planned. It has no number: `ideas/query-plan-tests.md`. Front matter holds only `created`; the body says what the idea is, where it came from, and the open questions.

When an idea is taken into work, `git mv` it to `tasks/` under the next free number, add `type` and `priority`, and rewrite it in the task format. A rejected idea moves to `rejected/` like a task.

## Rejected

`tasks/rejected/` keeps the tasks and ideas the maintainer decided not to do, so the reason stays next to the proposal and the same proposal is not made again. Before you propose a task or an idea, look there; propose a rejected one again only when something changed since, and say what.

Only the maintainer rejects. The file is not deleted:

1. Write `## Rejected` right after the title: the maintainer's decision with its date, and why.
2. Add `rejected: YYYY-MM-DD` to the front matter.
3. `git mv` the file to `rejected/`. It keeps its name, so its number stays taken. Commit message: `tasks/rejected/<file>: rejected`.

A rejected task has no `## Release note`: release notes are built from `done/` only. When a rejected task is taken up again, `git mv` it back to `tasks/`, drop `rejected:`, and keep the `## Rejected` text under `## Notes`.

## GitHub Issues

GitHub Issues are the inbox for users of the packages: they report problems and ask for features there. The maintainer and the agents do not open issues for their own work, and an issue does not give a task its number.

When an issue is taken into work:

1. Create the task file with the next free number and `issue: 105` in the front matter. The details live in the file.
2. Answer in the issue with a link to the task file, once the file is on GitHub.
3. Close the issue when the release with the change is out, with a link to the release, not when the file moves to `done/`: until then the user cannot install the change.

An issue the maintainer decides not to do is closed with the reason. It gets a file in `rejected/` only when the same proposal is likely to come again.

Issues stay turned on in the repository, also when the list is empty: the release notes of 2.0.0 and `docs/features/project-id.md` link to old ones.
