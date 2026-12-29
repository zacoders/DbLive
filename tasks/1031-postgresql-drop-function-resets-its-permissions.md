---
type: docs
priority: medium
created: 2026-12-29
---
# Docs: `drop function` and `create function` in a code file reset the permissions (PostgreSQL)

## Problem
Found by the code review of 2026-12-29 before the release of 3.0.0. The pattern was there before this branch.

The docs show a PostgreSQL code file as `drop function if exists f(args);` and then `create function`. DbLive runs the file again on every change, and each run makes a new function with the default permissions: its grants are gone, and `PUBLIC` may execute it.

Verified on PostgreSQL 19:

```sql
revoke execute on function f(int) from public;
grant execute on function f(int) to app;
-- {postgres=X/postgres,app=X/postgres}

drop function if exists f(int);
create function f(int) ...;
-- the default: PUBLIC may execute it, app has no grant of its own
```

So a `security definer` function that was closed to other roles is open to all of them after the next change of its body, and the deployment says nothing.

The docs say when the drop is needed (another signature or return type), but the example file keeps it for good. `docs/existing-database.md` and `docs/llms/project.txt` say that production keeps its permissions because `create or replace` does. That is right, and does not hold for a file with a drop.

## Where
- `docs/llms/code.txt:41`, the example
- `docs/deployment/code.md:16`, `docs/llms/database.txt:48`, the tables of re-runnable patterns
- `docs/existing-database.md:45`, `docs/llms/project.txt:170`, the permissions
- `src/Demo/Demo.PostgreSQL.Chinook/Scripts/Code/`: `get_album_summary.sql`, `get_customer_total_spent.sql`, `get_top_tracks_by_genre.sql`

## Fix
- `create or replace function` is the pattern of the example and of the demo.
- For another return type or other names of the parameters: the drop and the create, and next to them `revoke` and `grant` of the function in the same file.
- Say what a drop does to the permissions.

- [ ] For another list of parameters `create or replace` makes a second function (an overload) and the old one stays. Is the drop then a breaking script, as for an old version of a procedure (§18.6)?

## Docs to update
The five files above.

## Done when
- [ ] A function that lost and one that kept its grants are run from the files on the page
- [ ] The question above is answered
- [ ] Docs and the demo updated

## Notes
- SQL Server is not affected: `create or alter` keeps the permissions.
