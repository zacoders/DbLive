---
type: bug
priority: low
created: 2026-12-26
---
# A test that changes objects can run in parallel when its text has an apostrophe outside a plain string

## Problem
Found by a code review of the branch before 3.0.0.

With `NumberOfThreadsForTestsRun` above 1, a test that changes database objects runs alone (0099-08-01). `SchemaChangeDetector` finds such tests by their text, after it removes the comments. It knows only plain `'...'` strings. An apostrophe in another kind of quotes shifts the pairs: a string is then read as the text between two strings, a `--` or `/*` in it as the beginning of a comment, and the `create`, `alter` or `drop` after it is removed with that comment.

Verified with the two regular expressions of the class. Each of these changes objects, and `ChangesObjects` gives `false`:

| Text | The apostrophe is in |
| --- | --- |
| `select 1 as [it's]; select '--'; drop table dbo.T;` | a name in brackets |
| `select 1 as "it's"; select '--'; drop table dbo.T;` | a name in double quotes |
| `select E'it\'s -- x'; create or replace function f() ...` | a PostgreSQL string with a backslash escape |
| `select $$it's$$; select '--'; drop table t;` | a dollar-quoted string, also `$a$it's$a$` |
| `/* a /* b */ it's */ select '--'; drop table t;` | a nested comment |

Such a test runs next to the others. On SQL Server another test can then call the procedure that it replaced, and fail, or pass, because of it: what 0099-08-01 prevents.

Rare: it needs more than one thread (the default is 1), such an apostrophe, and `--` or `/*` in a string after it.

## Where
- `src/DbLive/Deployers/Testing/SchemaChangeDetector.cs:23`: `ChangesObjects`, `StringOrCommentRegex`

## Fix
A mistake must go to the safe side: a word too many only makes a test run alone.

- [ ] `StringOrCommentRegex` also matches, and keeps as it does a string: `"..."`, `$tag$...$tag$`, `E'...'` with backslash escapes. And nested comments, which it removes.
- [ ] Names in brackets: on PostgreSQL `[` begins an array index or `array['a]', 'b']`, where the same rule would shift the pairs. The class does not know the provider, so check the text both ways, with the rule for brackets and without it: a test changes objects when either says so.

## Docs to update
None: the docs say that comments do not count and strings do.

## Done when
- [ ] The five texts of the table and a PostgreSQL array with `]` in a string are in `SchemaChangeDetectorTests.Changes_objects`
- [ ] The tests of `Changes_no_objects` still pass

## Notes
- The class is not in 2.0.0, so the release note is `None.`
