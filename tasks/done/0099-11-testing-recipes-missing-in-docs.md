---
type: docs
priority: medium
created: 2026-12-24
closed: 2026-12-25
---
# Testing: what already works and is not in the docs

## Release note
None. Documentation only.

## Problem
Three things work today, but a reader of the docs does not learn about them. Because of the first one a task proposed a new syntax for what `rows` already does (`rejected/0099-04-several-assertions-per-test.md`).

1. **One test checks several result sets.** `rows` and its variants compare as many actual result sets as there are expected ones, by position. So one test checks what a procedure returns and what it wrote to several tables. The docs only mention it in the description of `rows`, without an example. Verified on SQL Server 2025 and PostgreSQL 18:
   ```sql
   exec dbo.AddOrder @CustomerId = 7;
   select CustomerId, Status from dbo.Orders;
   select Event from dbo.OrderLog;

   select 'rows' as assert;

   select 7 as CustomerId, 'New' as Status;   -- what the procedure returned
   select 7 as CustomerId, 'New' as Status;   -- dbo.Orders
   select 'Created' as Event;                 -- dbo.OrderLog
   ```
   An empty result set among them is expected with a condition that is never true, `select 0 as OrderId where 1 = 0` (verified on both, also that the test fails when a row comes).

2. **Every code object needs a test that calls it.** A successful deployment does not show that the code works. Verified, both deployed without an error:
   - SQL Server: a procedure that reads a table that does not exist. A call of a missing procedure is only a warning.
   - PostgreSQL: a `plpgsql` function that reads a column that does not exist. A function in `language sql` fails at its creation.

   The hard rules (`docs/llms-full.txt` §0) do not say it.

3. **Run one test.** `dotnet test --filter "DisplayName~get_user"` runs the SQL tests with this text in their path. Verified with xUnit v2 on the PostgreSQL demo: about 6 seconds with `--no-build`, the start of the container included. An agent that changes one procedure needs it on every step.

## Fix
- [x] An example of 1 in §8.4 and in "Assertions".
- [x] A hard rule for 2 in §0, one or two lines, and a sentence where the docs describe the tests of the Code folder.
- [x] 3 in §13.2, §18.11, §18.12 and "Running tests in Visual Studio and CI". Check the option for xUnit v3 on Microsoft.Testing.Platform, where `--filter` of VSTest may not work. It works (Notes).

Open question:
- [x] A recipe that checks that a query uses an index, in plain SQL? Not in this task (maintainer, 2026-12-25); it is the idea `tasks/ideas/query-plan-tests.md`, whose experiments go further than the ones here. Verified: on PostgreSQL `set local enable_seqscan = off` and a `do` block that runs `explain (format json)` and looks for `Seq Scan` tell a table with the index from one without it, with two rows in the table; it checks a query, not the inside of a `plpgsql` function. On SQL Server the plan of a procedure (`sys.dm_exec_procedure_stats`, `sys.dm_exec_query_plan`) has a scan with two rows although the index is there, and the seek only with thousands of rows (5000 in the test). A check built into DbLive would fail such tests for no reason, so at most a recipe.

## Docs to update
- `docs/llms-full.txt` §0, §8.1, §8.4, §13.2, §18.11, §18.12
- `docs/unit-testing/index.md` ("Where tests live", "Assertions", "Running tests in Visual Studio and CI", "MSTest")
- `docs/gettingstarted.md`, `docs/deployment/code.md`, `docs/ai-agents.md`, `docs/llms.txt`

## Done when
- [x] The three items in `docs/llms-full.txt` and in the page about unit testing
- [x] `mkdocs build --strict` passes

## Notes
- 2026-12-24: found while an agent went through the testing features as a user (chat with the maintainer). "Verified" above means run that day, on `mcr.microsoft.com/mssql/server:2025-latest` and `postgres:18`.
- 2026-12-24: a check for broken code objects in the deployment test is not proposed. On SQL Server two system objects find them (verified): `sys.sql_expression_dependencies` lists missing tables and procedures, `sp_refreshsqlmodule` fails on a dropped column. On PostgreSQL a `plpgsql` body needs the extension `plpgsql_check`, which the `postgres:18` image does not have. A test that calls the object finds it on both engines.
- 2026-12-25, one test by a filter (verified):
  - xUnit v3 in VSTest mode, on the PostgreSQL demo: `DisplayName~get_album` runs one test, in any case of the letters; 13 seconds with the build, 6 with `--no-build`.
  - xUnit v3 on Microsoft.Testing.Platform (`xunit.v3` 4.0.3, `[SqlFact]`): the same filter works.
  - MSTest 4.5.3: `DisplayName~` finds no test, `Name~` works.
  - No test matches: exit code 0 in VSTest mode for xUnit and MSTest, 1 with `-- RunConfiguration.TreatNoTestsAsError=true`, 8 on Microsoft.Testing.Platform.
- 2026-12-25: the 6 seconds of the Problem are with `--no-build`, which runs the scripts of the last build. After a change of a script it tests the old one, so the docs tell to run the filter without it.
- 2026-12-25: the open question above says that the check of an index on PostgreSQL does not see the inside of a `plpgsql` function. That holds for `explain`; the counts of `pg_stat_xact_user_tables` see it (verified, in the idea).

## Result
- `docs/llms-full.txt`: rule 23 in §0 (every code object has a SQL test that calls it), the example with several result sets in §8.4, the filter in §13.2, §18.11 and, for MSTest, §18.12.
- `docs/unit-testing/index.md`: the sections "Several result sets in one test" and "Run one test". Short mentions in `docs/gettingstarted.md`, `docs/deployment/code.md`, `docs/ai-agents.md` and `docs/llms.txt`.
- Checked by running, no tests added: the examples with several result sets on SQL Server 2025 and PostgreSQL 18, also that an unexpected row fails them; the broken objects of rule 23; the filters of the Notes.
- New idea: `tasks/ideas/query-plan-tests.md`.
