---
type: docs
priority: medium
created: 2026-12-29
---
# Docs: the PostgreSQL backfill in batches overwrites what the application writes meanwhile

## Problem
Found by the code review of 2026-12-29 before the release of 3.0.0. The example was there before this branch.

```sql
update users set active = true
where user_id in (select user_id from users where active is null limit 10000);
```

When the application holds the lock of a row, the statement waits for it. After the commit PostgreSQL checks only the outer condition again, with the new version of the row. `user_id in (...)` is still true, so a row that is no longer `null` is set to `true`.

Verified on PostgreSQL 19: a session runs `update users set active = false where user_id = 1` and commits while the batch waits. User 1 ends with `active = true`. The change of the application is lost without an error.

The page recommends this for a table that the application uses at the same time.

## Where
- `docs/llms/migrations.txt:222`
- `docs/project/configuration.md:164`

## Fix
Repeat the condition outside:

```sql
update users set active = true
where active is null
  and user_id in (select user_id from users where active is null limit 10000);
```

Verified the same way: user 1 keeps `false`, the others get `true`.

The loop ends when a batch changes no row. A batch whose rows were all changed by the application meanwhile ends it too early, with rows left. Rare with 10000 rows; the last rows are the risk.

- [ ] Is that worth another end of the loop, such as `exit when not exists (select from users where active is null)`?

## Docs to update
- `docs/llms/migrations.txt` §18.7
- `docs/project/configuration.md` ("Item settings")

## Done when
- [ ] Both places have the condition, and say why it is there twice
- [ ] The question above is answered
- [ ] The example was run with a write of another session during a batch
