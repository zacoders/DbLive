---
created: 2026-12-25
---
# Tests of query plans: a procedure must read a table through an index

## Idea
A SQL test fails when a procedure stops using an index. A changed condition (`where CustomerId + 0 = @CustomerId`, a function over the column) or a dropped index keeps the result, so every test passes, and the procedure is slow only on the data of production.

Maintainer, 2026-12-25 (chat, while closing 0099-11): where a seek in an index is a must, the query can have a hint; where the plan needs more data, the test can prepare it; if the plan really matters, why not test it.

It started as an open question of `tasks/done/0099-11-testing-recipes-missing-in-docs.md`: a recipe in the docs that checks that a query uses an index.

## What works today, in plain SQL
Verified 2026-12-25 with tests run by DbLive on SQL Server 2025 and PostgreSQL 18: a table with an index on `CustomerId`, a procedure that can use it, and one that cannot (`CustomerId + 0 = @C`).

### SQL Server: a hint in the procedure
`from dbo.Orders with (forceseek) where CustomerId = @C`. Any test that calls the procedure is then a test of the plan, with two rows in the table and without a look at the plan:

| Case | The call |
|---|---|
| the index fits | passes |
| the condition cannot use an index, or there is no index on the column | Msg 8622, `Query processor could not produce a query plan because of the hints defined in this query.` |
| `with (index(IX_Gone))`, the index does not exist | Msg 308 |

That the query fails without its index is not a drawback (maintainer, 2026-12-25): the index comes from a migration, so it does not disappear in production, and a migration that drops it fails the test before the release. The price is another one: the optimizer cannot choose a scan where a scan is better.

### SQL Server: the test reads the plan
After the call the test takes the plan from `sys.dm_exec_procedure_stats` and `sys.dm_exec_query_plan` and looks for `Clustered Index Scan`, `Index Scan` or `Table Scan` in the `RelOp` elements.

| Data | Procedure that can use the index | Procedure that cannot |
|---|---|---|
| 2 rows | scan, although the index fits | scan |
| 20000 rows from `setup.test.sql` (`generate_series`) | seek | scan |
| 2 rows and `update statistics dbo.Orders with rowcount = 1000000, pagecount = 50000` | seek | scan |

- The rows cost little: 6 tests, each with its own 20000 rows, took about 2 seconds.
- The documentation of SQL Server calls `rowcount` and `pagecount` not supported. They need no rows at all.
- `set statistics xml on` in the test returns the plan of each statement as one more result set. DbLive could read it there without the plan cache.

### PostgreSQL: the test counts the scans
PostgreSQL has no hints; the extension `pg_hint_plan` is not in the image `postgres:18`. But `pg_stat_xact_user_tables` counts the scans of a table, also those inside a `plpgsql` function:

```sql
set local enable_seqscan = off;   -- a full scan only when no index fits, also with two rows
do $$
declare before bigint := (select seq_scan from pg_stat_xact_user_tables where relid = 'orders'::regclass);
begin
    perform get_orders(1);
    if (select seq_scan from pg_stat_xact_user_tables where relid = 'orders'::regclass) > before then
        raise exception 'orders is read without an index';
    end if;
end $$;
select 'no-error' as assert;
```

It passes with the index, and fails for the condition that cannot use it and after `drop index`. Compare with the count before the call, as here: the counts of the tests before it stay in the session.

## Open questions
- [ ] A recipe in the docs, or a feature of DbLive? The recipes above need no code in DbLive, and #99 prefers plain SQL over an API of our own (`tasks/rejected/0099-01-test-helpers.md`). On PostgreSQL the recipe is short; on SQL Server the hint is shorter still, and reading the plan is long (XQuery over the showplan).
- [ ] If a feature: what does a test say? "This table is not read by a full scan" is the same on both engines and survives a new server version. The name of an index or the whole plan does not.
- [ ] For which queries is a hint in the procedure good advice, when the optimizer can no longer choose a scan?
- [ ] SQL Server: the plan in the cache can come from an earlier test with other data. Does the test need `sp_recompile`, or `set statistics xml on` instead of the cache? Which permission does it need outside a container, where the login is not `sa`?
- [ ] PostgreSQL: partitioned tables and parallel workers, not checked.

## See also
- `tasks/done/0099-11-testing-recipes-missing-in-docs.md`
- `tasks/ideas/large-generated-project-for-performance.md`
