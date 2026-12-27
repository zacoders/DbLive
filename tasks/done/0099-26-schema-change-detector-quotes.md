---
type: bug
priority: low
created: 2026-12-26
closed: 2026-12-27
---
# A test that changes objects can run in parallel when its text has an apostrophe outside a plain string

## Release note
None. The rule that such tests run alone was never released without the fix.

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

Remove only a comment that is safe to remove (maintainer, 2026-12-27), instead of knowing every kind of quotes:

- [x] A line comment is removed when it has none of `'`, `"`, `]`, `$` and no `*/`, a block comment when it has none of the four characters and no `/*`. If the `--` or `/*` is in fact in quotes, the quotes end after such text, so no code is removed with it. This needs no provider and no list of quotes.
- [x] Any other comment stays, and a word in it counts.

## Docs to update
- `docs/llms-full.txt` §8.2: a comment with a quote character counts
- `docs/unit-testing/index.md` ("Tests that change database objects run alone"): the same

## Done when
- [x] The five texts of the table and a PostgreSQL array with `]` in a string are in `SchemaChangeDetectorTests.Changes_objects`
- [x] The tests of `Changes_no_objects` still pass
- [x] Docs updated

## Notes
- The class is not in 2.0.0, so the release note is `None.`
- 2026-12-27, verified: no apostrophe is needed. `select 1 as [--]; drop table dbo.T;` and `select $$ -- $$; drop table t;` gave `false` too.
- 2026-12-27, not taken: the first plan, a regular expression that also matches `"..."`, `$tag$...$tag$`, `E'...'` and nested comments, run with a rule for `[...]` and without it. It has to know both dialects, and a `do $$ ... $$` block becomes one string, so `-- create an order` in it makes the test run alone.
- The price: `-- the customer's order: create it` or `-- create table [dbo].[T]` makes a test run alone. Before, it did not.
- Known and left: `disable /* it's */ trigger` is not found, the comment stays between the two words. Before, it was found. Nobody writes it.
- 2026-12-27, verified with random texts of quotes, comments and `drop table t;`, against a small lexer of each dialect: of 346,287 texts that change objects the old expressions missed 2,024, the new one none. The texts are made to break it, so this is not how often it happens. The script is not in the repository.

## Result
- `SchemaChangeDetector`: `CommentRegex` instead of `StringOrCommentRegex`.
- Tests: 16 texts in `SchemaChangeDetectorTests.Changes_objects`, and 3 in `Changes_no_objects`. Before the fix 11 of the 16 failed: 9 changes that were not found, and the 2 comments with a quote that now count.
