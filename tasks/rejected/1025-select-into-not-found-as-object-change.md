---
type: bug
priority: low
created: 2026-12-29
rejected: 2026-12-29
---
# A test that creates a table with `select into` can run in parallel

## Rejected
Maintainer, 2026-12-29: rejected. The detector does miss these texts, but no wrong result came of it, and they are rare: they need more than one thread too. The code and the docs stay as they are; a code review does not report it again.

- A test must run alone because of a replaced procedure, which another session can run before the rollback. A table is protected by its locks: in the experiment (see Notes) the test next to it waited for the rollback and then got the right result.
- What is left is a longer wait, a timeout or a deadlock. A test that fails in the parallel run runs again alone anyway (0099-08).
- The fix has a price: harmless tests would run alone, for example with `output inserted.Id into dbo.Log` or, in PL/pgSQL, `select x into v`.

## Problem
Found by a code review of the branch `more-test-frameworks`, after 1018 to 1022 were closed.

With `NumberOfThreadsForTestsRun` above 1, a test that changes database objects runs alone (0099-08-01). `SchemaChangeDetector` finds such tests by their text. It misses two ways to change an object. Verified with `SchemaChangeDetector.ChangesObjects`, which gives `false` for each text:

| Text | What it changes |
| --- | --- |
| `select * into dbo.Copy from dbo.T` | creates `dbo.Copy`, as `create table` does, which is found |
| `drop table #t, dbo.Real` | drops `dbo.Real` |
| `drop table if exists #t, dbo.Real` | drops `dbo.Real` |

Such a test runs next to the others. That one of them then fails or passes because of it was not tried.

Rare: it needs more than one thread (the default is 1). The second and the third text are unusual.

## Where
`src/DbLive/Deployers/Testing/SchemaChangeDetector.cs:35`, `SchemaChangeRegex`: it has no `into`, and one `#` after `drop table` is enough to skip the whole statement.

## Fix
A mistake must go to the safe side, as in 0099-26: a word too many only makes a test run alone.

- `select ... into <table>`, not for `#t` and `tempdb..#t`. It must not count `insert into` and `merge into`: nearly every test has an `insert into`, often after a `select` without a semicolon between them, and all tests would run alone.
- `drop table` with a list: skip it only when every table of the list is temporary.

## Docs to update
Both list the words that DbLive looks for:
- `docs/llms/running-tests.txt` §8.2
- `docs/unit-testing/index.md` ("Tests that change database objects run alone")

## Done when
- [ ] The three texts are in `SchemaChangeDetectorTests.Changes_objects`
- [ ] `select * into #t from dbo.T` and `select 1 insert into dbo.T values ( 1 )` are in `Changes_no_objects`, and the texts there still pass
- [ ] Docs updated

## Notes
- The class is not in 2.0.0.
- `grant select on t to u` gives `false` too. The docs do not name `grant`, `revoke` and `deny`, and whether a test with one disturbs another test was not tried, so it is not part of this task.
- In PL/pgSQL `select x into v` sets a variable. Counted as a change it makes the test run alone, which is the safe side.
- 2026-12-29, verified on SQL Server 2025 with `sqlcmd`, without DbLive. Session 1 changes the object in a `Serializable` transaction and keeps it open for some seconds, session 2 then calls a procedure that reads the object:

  | Session 1 | Session 2 |
  | --- | --- |
  | replaces a procedure and calls it (for comparison) | gets the result of the replacement at once, 7 instead of 20 |
  | `select * into dbo.Copy from dbo.T` | waits, then `Invalid object name 'dbo.Copy'`, which is right after the rollback |
  | `drop table #t, dbo.Real` | waits, then gets the original row |
  | `drop table #t, dbo.Real`, then `select 7 as Id into dbo.Real` | waits, then gets the original row |

  `create table dbo.Copy`, which the detector finds, behaves like `select into`. A query of `sys.tables` or `object_id` in session 2 waits too.
- In the first run session 2 got its right answer in the second and the fourth case about 2 seconds before the rollback was due. The output of session 1 was not kept, so the reason is not known. In three more runs of the last three cases it waited until the rollback each time.
- Not tried on PostgreSQL.
