---
created: 2023-11-21
rejected: 2026-12-27
---
# Drop code objects that are no longer in the project after a deployment

## Rejected
Rejected by the maintainer on 2026-12-27, when the GitHub issues moved to files. On 2026-11-27 the maintainer decided that dropping old versions of code objects is a recipe that a project adds, not a part of DbLive (`tasks/done/XXXX-195-recipe-drop-old-versions-by-name.md`).

What a project does instead:
- An old version of an object is dropped in a breaking script next to its file, or by one breaking script that finds all old versions by name (§18.6 of `docs/llms-full.txt`, "One script for all old versions" in `docs/deployment/breaking-changes.md`).
- A file removed from the project is marked `removed` in `dblive.code`, and the deployment logs its path. The object stays in the database until a script drops it.

## Idea
From GitHub issue #4. After the code files are deployed, DbLive finds the code objects of the database that the project does not have, and drops them: `dbo.SaveDataV1` after the file came to hold `dbo.SaveDataV2`, or the objects of another branch after a switch of branches. System objects are left out, and only schemas from a list are cleaned, because the cleanup is destructive and can drop what nobody expects.

Ways to find the objects, from the comments of the issue:
- Compare the objects before and after the deployment. It does not work alone: an unchanged file is skipped, so its object looks like one the project does not have.
- Deploy every code file each time and drop the objects with an older modification time.
- Deploy the code to a temporary database and compare the lists. It needs a second database for every deployment.
- Drop all code objects and create them again.
- A breaking script that removes the old versions, written by the developer of the project. This one became the recipe.
