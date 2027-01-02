---
created: 2027-01-01
---
# Test a breaking script on prepared data (From Opus 5.6 xHigh)

## Idea
A migration test with one more step: data → migration → breaking script → check. `tasks/done/0099-16-migration-tests.md` left it out ("Scope": "a breaking test ... can come later"). No test runs a breaking script on rows today: the deployment test runs it on empty tables, a migration test stops before it.

Written by Claude (an AI agent). It came up 2027-01-01, when Claude tried to create a new project with DbLive 3.0.0 from the docs, a room booking database on PostgreSQL, and then compared DbLive with Atlas in the chat with the maintainer.

**Conclusion so far: not needed when a breaking script only drops, and it should only drop.** What is missing is that rule in the docs: see [How to correct the docs](#how-to-correct-the-docs).

## Why it is not needed
Maintainer, 2027-01-01:
- The breaking phase runs after all applications are updated, and everything is checked before it.
- The migration tests check before it that the data is right.
- Who wants to be safer copies the data into another table. The breaking script drops only the column, and that table stays.

An experiment agrees. Verified 2027-01-01 with the packages 3.0.0 on PostgreSQL 19 and SQL Server 2025, `price numeric(12,4)` becomes `numeric(10,2)`, with a row `10.1250`:

| How it is written | The tests of today |
|---|---|
| `002.breaking.sql` changes the type in place | all pass, and the breaking phase makes `10.13` of `10.1250` without an error |
| `002.amount.sql` adds a column `amount numeric(10,2)` and copies the prices, `002.breaking.sql` drops `price` | the migration test fails: `amount: expected 10.1250, actual 10.13` |

The first one is a wrong migration, not a gap in the tests: it changes rows at the point of no return. The second one is the usual expand/contract. The rows change in the migration, where a test sees them, and the old column is there until the breaking phase (on PostgreSQL with its old values only when the sync trigger is right, see below).

The same goes for a requirement on the rows. `alter column ... set not null` in a breaking script passes on empty tables and fails on a null in production (verified on both). The recipe of §18.5 adds the constraint without reading the existing rows, and the migration test checks that every row has its value.

All breaking scripts in `src/Demo` only drop, and one adds such a constraint. A test of them on rows would find nothing.

## Proposal: a rule in the docs
The docs show breaking scripts that only drop, but do not say that they must. They do not mention a narrowed type at all. An agent that wants to narrow one knows that it breaks the previous application, and rule 4 of `docs/llms.txt` sends what breaks it to the breaking script.

The rule: **a breaking script changes no rows.** It drops, and adds constraints that do not read the existing rows. What changes rows, a narrowed type too, is done in the migration, in a new column or table, and has a migration test.

### What a narrowed type needs on top of §18.5
Verified 2027-01-01 on PostgreSQL 19 and SQL Server 2025, with the sync triggers of §18.5 and `price numeric(12,4)` → `amount numeric(10,2)`:
- **PostgreSQL: the copy changes the old column too.** `set amount = price` fires the trigger, which takes it for a write of the new application and writes `10.1300` into `price`. The old value is lost in the migration, before the breaking phase. A test that compares `amount` with `price` passes, one that expects `10.1250` fails. With one more condition in the trigger `price` stays `10.1250`, and the writes of both applications are still synced:
  ```sql
  elsif new.amount is distinct from old.amount
    and new.amount is distinct from new.price::numeric(10,2) then
      new.price := new.amount; -- the new application
  ```
  SQL Server does not have the problem: its copy is `set Price = Price`, and the trigger writes `Amount` only.
- **A value that does not fit** (`99999999.9990`) fails the write of the previous application, through the trigger, on both servers (22003, Msg 8115). The application has to stop writing such values in an earlier release.

## How to correct the docs
Maintainer, 2027-01-01: the docs need the correction, this file stays in `ideas` for now. The docs are not changed yet. The texts below are proposals, and with them every file of `docs/llms/` stays under its 30,000 characters.

**1. `docs/llms.txt`, rule 4.** An agent always reads this file, so the rule belongs here. After "after the previous application is gone." add, and refer to Section 18.5 too:

> A breaking script changes no rows: it drops, and adds constraints that do not read the existing rows. No test runs it on rows, and there is no way back. A narrower type is a new column in the migration, and the breaking script drops the old one. (Sections 5.5, 6.1, 18.5)

In the list of files, `rename-column.md`: "Open it before you rename a column, **give it a narrower type** or move it to another table ...".

**2. `docs/llms/rename-column.md` §18.5**, a paragraph after "One migration, not several." (518 characters, the file then has 29,980):

> **A column that gets a narrower or another type** goes the same way, as a new column. The conversion can round without an error, and a value that does not fit fails the copy and, through the trigger, writes of the previous application: stop writing such values in an earlier release. The test of the copy expects literal values, not those of the old column. PostgreSQL: the copy fires the trigger, which rounds the old column too. Add to its first `elsif`: `and new.amount is distinct from new.price::numeric(10,2)`.

**3. `docs/llms/migrations.md` §18.4**: "To rename or move a column: Section 18.5." becomes "To rename, move or narrow a column: Section 18.5." The file has 29,967 characters, so there is no room for the rule in §5.5 without moving something out. Rule 4 is enough.

**4. `docs/deployment/breaking-changes.md`**, a new section before "With and without the earlier breaking scripts":

> ### A breaking script changes no rows
>
> A breaking script drops what the previous application used. It can also add a constraint that does not read the existing rows (`with nocheck` on SQL Server, `not valid` on PostgreSQL). It does not convert, move or fill rows: no test runs it on rows, and after it the old values are gone.
>
> What changes rows is done in the migration, next to the old data, and a [migration test](../unit-testing/migration-tests.md) checks it. So a column that gets a narrower type is a new column:
>
> ```
> 002.breaking.sql      changes the type of Price          wrong: 10.1250 becomes 10.13, and all tests pass
>
> 002.migration.sql     adds Amount, a sync trigger, copies Price
> 002.copy.test.sql     expects 10.1250 in Amount          fails: the loss is seen before the release
> 002.breaking.sql      drops the trigger and Price        right
> ```
>
> The old column is the copy of the old values until the breaking phase. To keep them longer, copy them into a table of their own, which the breaking script does not drop. Let the sync trigger write that table too: a copy made only in the migration misses what the previous application writes later.

**5. `docs/deployment/zero-downtime.md`**
- "The golden rule", at the end of "Breaking contracts the schema ...": "It changes no rows: that is done in the migration, where a test sees it."
- "Step 1", after "When reshaping storage, add the new structure alongside the old": "(for a narrower type too: a new column)".
- "Pre-flight checklist", the last item: "The breaking script drops **every** superseded object, column, and temporary trigger, **and changes no rows**."

## If the test is wanted after all
- It is a third `DeployAsync` in `MigrationTestRunner.RunStepsAsync`, with `DeployBreaking = true` and `UpToMigrationVersion = test.Version`. A prototype of 12 lines in a copy of the repository found the changed price and the null on both servers.
- The name `002.prices-are-kept.breaking.test.sql` is an `InvalidScriptNamesException` in 3.0.0 (verified), so it is free, and no major version is needed.

## Open questions
- [ ] Does a demo get a narrowed column, so that tests run the recipe? The scripts of §18.5 are copies of demo scripts, this one would not be.

## See also
- `tasks/rejected/1032-breaking-script-drops-the-column-without-a-check-of-the-copy.md`: a check in the production script, rejected for the same reason, the tests check the copy
- `tasks/ideas/migration-breaking-change-check.md`: what belongs in a breaking script
