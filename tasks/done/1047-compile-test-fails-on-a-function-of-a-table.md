---
type: bug
priority: medium
created: 2027-01-01
closed: 2027-01-01
---
# The test that all code compiles fails on a function that a table uses (SQL Server)

## Release note
None. Docs and demo project. The test of 1046 is not released yet.

## Problem
Found by the code review of 2027-01-01 before the release of 3.0.0.

`Tests/code-compiles.test.sql` of DemoMSSQL fails on a healthy database when a check constraint, a default or a computed column uses a function without `schemabinding`. `sp_refreshsqlmodule` alters the object, and SQL Server does not allow that while a table uses it.

Verified on SQL Server 2025 with the baseline of `docs/existing-database.md`, where `CK_Phone` of `dbo.Users` uses `dbo.IsValidPhone`:

```
SQL_SCALAR_FUNCTION [dbo].[IsValidPhone]: Cannot ALTER 'dbo.IsValidPhone' because it is being referenced by object 'CK_Phone'.
```

The same with a function in a default and in a computed column (verified). The old objects of `create default` and `create rule` fail too (verified).

The docs tell every SQL Server project to copy this file, and `docs/existing-database.md` tells it to keep such functions in a migration. A project that follows both gets a failed SQL test and a failed deployment test although nothing is broken.

## Where
- `src/Demo/DemoMSSQL/Scripts/Tests/code-compiles.test.sql:17`, the `where` of the cursor
- `docs/unit-testing/index.md`, "All code still compiles (SQL Server)": the page includes the demo file
- `docs/llms/writing-tests.md` §8.1, the link to the file

## Fix
Leave out of the cursor what `sp_refreshsqlmodule` cannot refresh:

1. Functions that a table uses: `sys.sql_expression_dependencies` has a row with the function as the referenced object and `is_schema_bound_reference = 1` (maintainer, 2027-01-01). The test passes then (verified).
2. Modules of type `D` and `R`, the objects of `create default` and `create rule`.

The comment at the top of the script gets one more line under "Not found": a missing column in a function that a table uses.

This does not go against the decision of 2027-01-01 in `done/1046-demo-test-that-code-compiles.md`, no check of `sys.sql_expression_dependencies`. That was about a search for missing objects, which gave false positives. Here the view only says which functions to skip.

## Docs to update
- `docs/unit-testing/index.md`, "All code still compiles (SQL Server)": the limit
- `docs/llms/writing-tests.md` §8.1: the limit, in a few words; the file is close to its limit of 30 000 characters

## Done when
- [x] The test passes on SQL Server with a function in a check, in a default and in a computed column, and with an object of `create default` and of `create rule`
- [x] It still finds a missing column in a procedure, a view, a trigger and a function that no table uses
- [x] The comment of the script names the limit
- [x] The tests of DemoMSSQL pass
- [x] Docs updated

## Notes
- `is_schema_bound_reference = 1` and a list of the types of the referencing object (`C`, `D`, `U`) skip the same functions (verified on SQL Server 2025). The flag needs no join and no list: it is 1 for the references from a check, a default and a computed column, and 0 for those from code without `schemabinding`.
- A function that only another function calls is still checked, also when a table uses the caller (verified).
- To ignore error 3729 (`Cannot ALTER ...`) in the `catch` does not work: the error rolls back the transaction of the test (verified), and DbLive fails a test whose transaction ended.
- `sp_refreshsqlmodule` does not find the objects of `create default` and `create rule` at all: `Could not find object '[dbo].[OldRule]' or you do not have permission.` (verified).
- Not done: `sys.dm_sql_referenced_entities` returns `is_incomplete = 1` for a function with a missing column and alters nothing (verified on a function in a check), so it could check the skipped functions too. Too much for a rare case: a function in a check that reads a table.
- `docs/llms/writing-tests.md` has 29 995 of 30 000 characters now. The next addition has to shorten something or move a section.

## Result
- `Tests/code-compiles.test.sql` of DemoMSSQL leaves out the functions that a table uses and the objects of `create default` and `create rule`. The comment of the script and both docs pages name the limit.
- No change in DbLive.
- Tests, on SQL Server 2017 and 2025: the script passes with a function in a check, a default and a computed column and with both old objects. After a column is dropped it lists the procedure, the view, the trigger and the function that no table uses, and nothing else.
- Through the deployment test, with the baseline of `docs/existing-database.md` and the same kinds of objects added: the script before the change fails, the new one passes, and it fails after a breaking script that drops a column which a procedure reads.
- `DemoMSSQL.Tests` (without `LocalOnly`) and `DemoMSSQL.MSTest.Tests` pass.
