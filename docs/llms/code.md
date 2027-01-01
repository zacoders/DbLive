# DbLive: code objects, BeforeDeploy and AfterDeploy

> One file of the DbLive reference for AI agents. Read https://zacoders.github.io/DbLive/llms.txt first: it has the hard rules ("rule 14") and says when to open which file.
> Sections by file, `https://zacoders.github.io/DbLive/llms/<file>`: `code.md` 6, 7, 18.6; `csharp-api.md` 11.1, 11.2, 11.3, 11.4, 11.5; `database.md` 15, 16; `deployment.md` 10, 12, 18.8; `docker-image.md` 19; `exceptions.md` 17.1; `files-and-settings.md` 4, 9; `migrations.md` 5, 8.6, 18.3, 18.4, 18.7, 18.9; `project.md` 2, 3, 14, 18.1, 18.2, 18.10, 18.11; `rename-column.md` 18.5; `running-tests.md` 8.2; `test-failures.md` 17.2; `test-frameworks.md` 11.6, 13, 18.12; `writing-tests.md` 8.1, 8.3, 8.4, 8.5.

## 6. Code objects

- Every `*.sql` under `Code/` that is not a test (`*.test.sql`), a breaking script (Section 6.1) or `setup.test.sql` is a code item, identified by its relative path, ignoring case (for example `Code/dbo/GetUser.sql`).
- A code item is executed when no `applied` record with the same relative path and content hash exists in `dblive.code`. Unchanged files are skipped (logged as `[hash match]`).
- A changed, moved or renamed file is executed again. A rename that changes only case (`GetUser.sql` to `getUser.sql`, `Code` to `code`) keeps the identity of the file, so it is not executed again. **DbLive never drops code objects** (DBAs may create objects outside DbLive). A procedure removed from the repository stays in the database until a breaking script drops it.
- A deleted file: every deployment with `DeployCode = true`, after the code deployed successfully, sets `status = 'removed'` (and `verified_utc` = now) on the `dblive.code` rows whose file is neither a code file nor a breaking script of the Code folder of the project. The object stays. If the file comes back, its row is not `applied`, so it is executed again and the object is restored: a file brought back by a later release (`git revert` of its deletion) runs again even if its content did not change, because the breaking phase may have dropped its object in between.
- Manual changes made directly in the database are not detected: the file hash still matches, so the file is not re-run. To force a redeploy, change the file, or delete its row from `dblive.code` (`delete from dblive.code where relative_path = lower('Code/dbo/GetUser.sql');`).
- Before the code files run, DbLive sets `status = 'applying'` on the `applied` rows of the files it is going to run (their content changed), with one command; `content_hash` and `applied_utc` keep the last success. A successful run writes `applied` with the new hash. A failed code file writes nothing else to `dblive.code`: its row stays `applying`, and the error is in the exception and the log. The message of its `CodeDeploymentException` names the file on its first line (the messages quoted below) and holds the error of the server on the next lines, as `SqlError` gives it (Section 11.2): on SQL Server with the line of the file where the failed `GO` batch starts. The next deployment runs the file again whatever its content, also when the content comes back to the one of the last success (`git revert`, a redeploy of the previous release): a run that is not confirmed may have changed the database, such as an In-Memory OLTP file applied in part (below), or a file that committed when its row was not written (a broken connection, a stopped process). The files of all groups are marked before the first group runs: a file of a later group that did not start, because an earlier group failed, stays `applying` and runs once more. With `TransactionWrapLevel: Deployment` the mark is rolled back with the rest of a failed deployment.
- Execution order: groups listed in `CodeSubFoldersDeploymentOrder` (in that order), then everything else; a group starts when the group before it has finished. Inside a group the files are deployed in rounds. Up to `NumberOfThreadsForCodeDeploy` (10) files of a round run in parallel; the files that failed form the next round, which starts when every file of the round before has finished. So a file is not retried while a file of its round still runs, and a view that uses a function deployed later in the same group succeeds in a later round, however long the function takes. Dependencies are resolved inside a group only: a file that needs a file of a later group fails. When a round deploys no file, the files left fail for another reason than the order: `CodeDeploymentAggregateException`, with the errors of the files of that round as its inner exceptions. Every round but the last deploys a file, so a group of N files takes at most N rounds; there is no setting for the number of attempts. Retries are for the order of dependencies, not for transient errors: a file that fails on a deadlock or a lock timeout is tried again only when another file of its round succeeded. Exception: with `TransactionWrapLevel: Deployment` a file whose error ended the deployment transaction is not retried, and the deployment fails at once with the error of the file (`Deploy code file error. File path: <path>. The error ended the deployment transaction, so the file is not retried.`). Nor is a file that ended the transaction it ran in with `COMMIT` or `ROLLBACK` (Section 10), with every `TransactionWrapLevel`: `Deploy code file error. File path: <path>. The file ended the deployment transaction, so it is not retried.`, or `... The file ended its transaction, so it is not retried.` outside the deployment transaction. Nor is a SQL Server file that left a transaction open, `BEGIN TRANSACTION` without `COMMIT` (Section 10): `Deploy code file error. File path: <path>. The file left a transaction open, so it is not retried.`; the deployment fails at once with that error. Nor is a SQL Server file that left `SHOWPLAN_*` on (Section 10): `... The file left SHOWPLAN on, so it is not retried.`, or ran `EXECUTE AS` without `REVERT` (Section 10): `... The file did not go back to its user, so it is not retried.` Nor is a SQL test under a wrong name (Section 8.1), on both providers: `... The file is a SQL test, so it is not retried.` With `Deployment` nor is a SQL Server file that fails with an error inside a transaction it began (`begin tran; exec dbo.Missing;`): the error leaves the deployment transaction usable, but SQL Server cannot roll back the transaction of the file alone, and DbLive rolls back the whole one (Section 10): `Deploy code file error. File path: <path>. The file failed inside a transaction that it began, and DbLive rolled back the deployment transaction with it, so it is not retried.`, with the error of the file on the next lines. On SQL Server most errors leave the transaction open, but it is rolled back by any run-time error with `XACT_ABORT ON` (a missing dependency included), by a failed conversion and by a deadlock. `set xact_abort on` applies to the rest of the file that runs it (all its `GO` batches), not to the scripts after it: each script gets a reset session. On PostgreSQL every error aborts the transaction, but in the deployment transaction each code file runs under a savepoint (`dblive_code_item`): after an error DbLive rolls back to it, which undoes the statements of the failed attempt and makes the transaction usable again, so files are retried as without a transaction. On both providers the transaction also ends when the connection breaks (an error of severity 20 or more on SQL Server, a terminated session) or `DeploymentTimeout` passes; that file is not retried either (after `DeploymentTimeout` the deployment fails with `ExecutionTimeoutException`, Section 10). Order the dependencies that such errors hit with `CodeSubFoldersDeploymentOrder`, and on SQL Server leave `set xact_abort on` out of code files.
- Put objects other code depends on, such as schemas and types, in a group listed first: `"CodeSubFoldersDeploymentOrder": ["schemas"]`.
- A function that a table uses (a check, a default, a computed column) is a part of the table and belongs to a migration, before it. In `Code/` it runs after that migration, and on SQL Server `create or alter` of it fails: `Cannot ALTER ... because it is being referenced by object ...`. An indexed view (SQL Server) goes there too: Section 16.
- `CodeSubFoldersDeploymentOrder` entries are folder paths relative to `Code`, matched as path prefixes (case-insensitive). Nested entries may use `/` or `\`: `"dbo/functions"` and `"dbo\\functions"` work on any OS. An entry that matches no code files logs a warning, also in a project without code files, and forms an empty group.
- Each code file runs in a transaction of its own, so it is applied as a whole or not at all, with every `TransactionWrapLevel` but `Deployment`. On SQL Server DbLive runs the `GO` batches of the file between `begin transaction` and `commit` on one connection: a batch that fails rolls back the batches before it. Under MARS such a transaction would end with its first batch, so DbLive rejects `MultipleActiveResultSets=True` (Section 11.1, `SetDbConnection`). On PostgreSQL the file is one command, which DbLive runs between `begin` and `commit` too. A file that ends this transaction itself (`COMMIT`, `ROLLBACK`) fails and is not retried (Section 10). The files of a round still run in parallel, each on its own connection, at `TransactionIsolationLevel`; `CodeItemTimeout` is the timeout of the whole file (all its `GO` batches on SQL Server), the transaction has none of its own. A statement that SQL Server does not allow in a transaction fails in a code file (`ALTER DATABASE statement not allowed within multi-statement transaction.`, full-text DDL), and so does a statement that PostgreSQL does not allow in a transaction block (`create index concurrently`, `vacuum`, a `do` block or `call` that commits), also alone in its file: put it into a migration with `"TransactionWrapLevel": "None"`.
- Exception on SQL Server: a code file with In-Memory OLTP DDL (a natively compiled procedure, function or trigger, a memory-optimized table type) runs without a transaction of its own, as every code file did in DbLive 1.5: SQL Server does not allow that DDL in a transaction (Msg 12331, which rolls the transaction back). DbLive finds such a file by the whole word `native_compilation` or `memory_optimized` anywhere in its text, also in a comment or a string (`is_memory_optimized`, `uses_native_compilation` and `memory_optimized_data` do not count), and logs `Code file <path> runs without a transaction of its own: ...`. Its `GO` batches commit one by one, and a batch that fails leaves the batches before it applied: keep such an object alone in its file. When such a file fails in part, its row stays `applying` (above): the next deployment runs it again, also when its previous content comes back (`git revert`, a redeploy of the previous release), and that content restores the object. Write the file so that it runs again from any batch it stopped at (`create or alter`, `drop ... if exists`). DDL that has neither word, such as a `drop` of a natively compiled procedure alone or DDL in dynamic SQL, still fails with Msg 12331: keep the `drop` in the file that creates the object, or put it into a breaking script of the Code folder (Section 6.1), which runs without a transaction. With `TransactionWrapLevel: Deployment` such a file runs in the deployment transaction and fails, as in 1.5. The `MEMORY_OPTIMIZED_DATA` filegroup that SQL Server needs for these objects is added with `ALTER DATABASE`: in a migration with `"TransactionWrapLevel": "None"`.
- With `TransactionWrapLevel: Deployment` code deploys single-threaded inside the deployment transaction instead. When an error ends that transaction (some errors on SQL Server, a broken connection, the deployment timeout: see the retries above), the file is not retried: order the dependencies with `CodeSubFoldersDeploymentOrder`. On PostgreSQL the rollback to the savepoint of a failed file undoes its statements in the deployment transaction. Each such savepoint of a file that changes something is a subtransaction: a deployment transaction with more than 64 of them (attempts of code files count) overflows the subtransaction cache of its session, and while it runs, other sessions check row visibility through `pg_subtrans`, a known slowdown of a busy server and its replicas.
- Per-file timeout: `CodeItemTimeout` (30 seconds by default), for the whole file on both providers: on SQL Server for all `GO` batches of the file together (Section 10). A file that runs longer fails with `ExecutionTimeoutException` (`Execution Timeout Expired. The script ran longer than its timeout of 00:00:30.`), and none of its batches stays applied.
- One file can create several objects. SQL Server: separate batches with `GO`. Keep one logical object per file: redeploys stay small.

Versioned interface pattern (zero downtime): keep one file per logical object and rename the object when its contract changes (`GetUsers_v1` becomes `GetUsers_v2` in the same file). The old version stays in the database for old application instances; drop it later in a breaking script next to the file (Section 6.1). To bring `GetUsers_v1` back as the current version, revert the file in git and deploy a new release: its hash differs, so it runs again; `GetUsers_v2` stays (Section 18.8). Not in a project with one breaking script that drops the old versions by name (Section 18.6): it would drop `GetUsers_v1`, so give the old contract the next number (`GetUsers_v3`).

SQL Server code file:

```sql
create or alter proc dbo.GetUser_v2
    @UserId int
as
    select UserId, Name
    from dbo.Users
    where UserId = @UserId
go
```

PostgreSQL code file:

```sql
create or replace function get_customer_total_spent(p_customer_id int)
returns numeric(12,2)
language plpgsql
as
$$
begin
    return (select coalesce(sum(i.total), 0) from invoice i where i.customer_id = p_customer_id);
end;
$$;
```

PostgreSQL: no `drop function` before `create` in a code file (verified on PostgreSQL 19). It loses the grants, so `PUBLIC` may execute the function again, and fails when a view uses the function (`2BP01`), though not in a new database, where the tests run. Another return type, `returns table` column or parameter name (`42P13`) and other parameters (a second function; `f(1)` can fail: `is not unique`) are a new contract: a new name (Section 18.6). Permissions: Section 16.

PostgreSQL: a function or procedure with the SQL-standard body `begin atomic ... end` (PostgreSQL 14) cannot be deployed, in a code file or in any other script. Npgsql splits a script into statements at each `;` outside quotes, comments and parentheses, also at a `;` inside that body, and the server reports the cut statement as `42601: syntax error at end of input`, on every deployment. To that error DbLive adds a line that names `begin atomic` (in the message and in `SqlError`, Section 11.2) when the script has the words, anywhere in its text. Write the body as a string (`as $$ ... $$`, above) or, for one expression, as `return <expression>`, which has no `;` inside: `create or replace function add_numbers(a int, b int) returns int language sql return a + b;`. `pg_dump` and `pg_get_functiondef` script a function created with `begin atomic` with that body (Section 18.2).

### 6.1 Breaking scripts of the Code folder

Drop old versions of code objects here, next to the code they clean up. A code-only release needs no migration.

```
Code/dbo/GetUser.sql             create or alter proc dbo.GetUser_v2 ... (was GetUser_v1)
Code/dbo/GetUser.breaking.sql    drop proc if exists dbo.GetUser_v1;
```

- Names (ignoring case, any subfolder of `Code/`): `<name>.breaking.sql` next to `<name>.sql`, or `breaking.sql` for its folder. The pair is a naming convention only: DbLive does not link a breaking script to a code file, so a breaking script without a code file is valid (a procedure retired together with its file).
- Never deployed as code, never a test. `<name>.b.sql`, `b.sql` and `breaking.<name>.sql` → `InvalidScriptNamesException` (Section 4.1).
- Run in the breaking phase (`DeployBreaking = true`) after the guard and **before** the breaking items of migrations (Section 5.5), so dependents are dropped first: on PostgreSQL a view `_v1` blocks the `drop column` of a migration breaking script. Order: by relative path, ordinal, ignoring case.
- **No state: every script runs on every breaking deployment**, like AfterDeploy runs on every deployment. They must be idempotent (`drop ... if exists`): on a new database `_v1` never existed. A second run must not change the schema either: a condition checked on an object the script itself drops later (`if object_id('dbo.GetUser_v1') is null alter table ... drop column ...; drop proc if exists dbo.GetUser_v1;`) makes the second run drop more. `[SqlDeployFact]` runs every script a second time and compares the schema (Section 13.3). A failure in the middle of a script leaves some old objects dropped and others not (on PostgreSQL a multi-statement file is one implicit transaction and is rolled back as a whole); the next breaking deployment finishes the job. Without state a revert keeps working: N+1 breaking drops `_v1` → N+2 reverts the code file and deletes the breaking script (`_v1` is back) → a later release that brings the breaking script back drops `_v1` again in its breaking deployment.
- Execution: each file runs without a transaction of its own, unlike a code file (inside the deployment transaction with `TransactionWrapLevel: Deployment`), isolation level `TransactionIsolationLevel`, timeout `CodeItemTimeout` for the whole file (Section 10). No item settings files. A failed script stops the deployment with `CodeDeploymentException`: the message names the file on its first line (`Deploy code breaking script error. File path: <path>`) and holds the error of the server on the next lines, as for a code file (Section 6); the inner exception is the `DbLiveSqlException`. The scripts after it do not run. A script that is a SQL test fails, and what it committed stays (Section 8.1).
- Each successful run writes the file's row in `dblive.code`: `item_type = 'breaking'`, `status = 'applied'`, `content_hash`, `applied_utc` (time of the last successful run), `execution_time_ms`. A failed run writes nothing: the row keeps the last success, and the error is in the exception and the log. A deployment with `DeployCode = true` of a build without the file, after its code deployed, marks its row `removed` and sets `verified_utc` (Section 6); a later run does not clear `verified_utc`.
- No checksum protection. Code is deployed by state: to bring an old version of an object back, revert its file in git and deploy a new release (Section 18.8).
- Old version in a file of its own (`GetUser_v1.sql`) that build N+1 deletes: put `drop proc if exists dbo.GetUser_v1;` into `GetUser_v1.breaking.sql` (no code file next to it). N+1 marks the row of `GetUser_v1.sql` `removed` (Section 6), so a later release that brings the file back executes it again and restores `GetUser_v1`.
- Before this feature a code-only release needed a new migration version with a trivial migration (`select 1;`) only to carry the drop in its breaking script. Do not create such versions any more.

## 7. BeforeDeploy and AfterDeploy

- `BeforeDeploy/*.sql` runs after the migration items are recorded and before migrations; `AfterDeploy/*.sql` runs after the breaking step.
- They run on **every** deployment, whatever the `DeployParameters` flags (also with the `Breaking` preset). Nothing is skipped by hash; `dblive.folder_items` only records the last run.
- Order: by relative path, ordinal, ignoring case (`BeforeDeploy/01.sql`, `BeforeDeploy/02.sql`, `BeforeDeploy/sub/01.sql`); subfolders are included. Number the files to control the order.
- Not wrapped in a transaction (unless `TransactionWrapLevel` is `Deployment`; a script must not end that transaction then, Section 10). Timeout of each file, for the whole file (Section 10): `BeforeDeployFolderTimeout` / `AfterDeployFolderTimeout` (6 hours).
- A failed script stops the deployment with `FolderDeploymentException` (Section 17): the message names the file and contains the SQL error. The scripts after it do not run; the scripts before it stay applied (without the deployment transaction). `dblive.folder_items` records only a run that succeeded. A script that is a SQL test fails, and what it committed stays (Section 8.1).
- The database can be empty when BeforeDeploy runs (first deployment).
- Use them for idempotent maintenance: permissions, refreshing reference data with `merge`, enabling database options, statistics. An `ALTER DATABASE` option that needs the database to itself (`READ_COMMITTED_SNAPSHOT`) takes `WITH ROLLBACK IMMEDIATE`, which ends the sessions of the database (Section 16): check the option first, so that the statement runs only when the option changes, not on every deployment: `if (select is_read_committed_snapshot_on from sys.databases where database_id = db_id()) = 0 alter database current set read_committed_snapshot on with rollback immediate;`. With `TransactionWrapLevel: Deployment` no `ALTER DATABASE` runs here: the folder runs in the deployment transaction.
- Not a place for breaking changes such as dropping an old procedure version: AfterDeploy also runs with `DeployParameters.Default`, before the old application is gone. Use a breaking script of the Code folder (Section 6.1), which runs on every breaking deployment only.
- Only the folder names `BeforeDeploy` and `AfterDeploy` (or the names set by `BeforeDeployFolder` / `AfterDeployFolder`) are run. Another folder in the scripts root, for example `PostDeployment`, fails the deployment with `FilesOutsideProjectFoldersException` (Section 4).

### 18.6 Change a procedure's contract
Rename the object in its file (`GetUser_v1` → `GetUser_v2`), update the test file, and create (or extend) the breaking script next to the file: `Code/dbo/GetUser.breaking.sql` with `drop proc if exists dbo.GetUser_v1;` (PostgreSQL: `drop function if exists get_user_v1(int);`). No migration is needed. Always `if exists`: the script runs on every breaking deployment (Section 6.1). When `_v3` replaces `_v2` later, replace the content with the drop of `_v2`; keeping the old drops is harmless. Do not put the drop into AfterDeploy (Section 7), and do not create a migration version only to carry the drop. If only the implementation changes and the contract stays the same, keep the name and just edit the file.

**One breaking script for all old versions.** Instead of a breaking script next to each file, a project with a versioned interface can drop the old versions by name in one breaking script of the Code folder: every object named `<name>_v<N>` for which an object of the same kind, schema and `<name>` with a greater `N` exists. The breaking phase starts only when no application calls the old versions (step 4 of Section 18.5), so the script drops what the scripts next to the files would drop, and no drop has to be written for each change. Use it only when all of these hold:
- Every interface object has `_v<N>` in its name from the first version on (`GetUser_v1`, not `GetUser`). An object without it is never dropped by the script.
- **The version number only grows.** To bring an old contract back, give it the next number (`GetUser_v3` with the body of `_v1`); never revert the file to the lower name, as Section 6 and Section 18.8 describe for a project without this script. DbLive never drops code objects, so `_v2` stays in the database, and the script drops `_v1`, which the application calls again. Neither the SQL tests nor `[SqlDeployFact]` find it: their new database never had `_v2`.
- No database gets a version that the repository does not have, for example a shared development database where branches are deployed: the same failure.

SQL Server (verified on SQL Server 2017 and 2025):
```sql
-- Code/drop-old-versions.breaking.sql
-- Drops every version but the latest of each procedure, function, view and user-defined type
-- named <name>_v<N> in the listed schemas: dbo.GetUser_v1 and dbo.GetUser_v2 when dbo.GetUser_v3 exists.
-- The version number only grows: never give a file a lower version name again.
declare @drops table (id int identity primary key, stmt nvarchar(max) not null);

with objects as (
    select schema_name(schema_id) as schema_name, name,
           case type when 'V' then 1 when 'P' then 2 else 3 end as kind
    from sys.objects
    where type in ('V', 'P', 'FN', 'IF', 'TF') and is_ms_shipped = 0
    union all
    select schema_name(schema_id), name, 4
    from sys.types
    where is_user_defined = 1
), versioned as (
    select o.schema_name, o.name, o.kind,
           left(o.name, len(o.name) - x.p - 1) as base_name,
           try_cast(d.digits as int) as version
    from objects o
    cross apply (select charindex('v_', reverse(o.name)) as p) x
    cross apply (select case when x.p > 1 then right(o.name, x.p - 1) end as digits) d
    where o.schema_name in (N'dbo') -- the schemas of the project
      and d.digits not like '%[^0-9]%'
), latest as (
    select *, max(version) over (partition by schema_name, kind, base_name) as latest_version
    from versioned
    where version is not null
)
insert @drops (stmt)
select N'drop ' + choose(kind, N'view', N'proc', N'function', N'type') + N' '
       + quotename(schema_name) + N'.' + quotename(name) + N';'
from latest
where version < latest_version
order by kind, schema_name, name;

declare @id int = 0, @stmt nvarchar(max);
while 1 = 1
begin
    select top (1) @id = id, @stmt = stmt from @drops where id > @id order by id;
    if @@rowcount = 0 break;
    exec sp_executesql @stmt;
end;
```

PostgreSQL (verified on PostgreSQL 13 and 18):
```sql
-- Code/drop-old-versions.breaking.sql
-- Drops every version but the latest of each function, procedure and view
-- named <name>_v<N> in the listed schemas: get_user_v1 and get_user_v2 when get_user_v3 exists.
-- The version number only grows: never give a file a lower version name again.
do $$
declare
  old_views text;
  old_routines text;
begin
  with objects as (
    select n.nspname as schema_name, p.proname as name, p.prokind::text as kind,
           format('%I.%I(%s)', n.nspname, p.proname, pg_get_function_identity_arguments(p.oid)) as target
    from pg_proc p
    join pg_namespace n on n.oid = p.pronamespace
    where p.prokind in ('f', 'p')
      and not exists (select from pg_depend d where d.classid = 'pg_proc'::regclass and d.objid = p.oid and d.deptype = 'e')
    union all
    select n.nspname, c.relname, 'v', format('%I.%I', n.nspname, c.relname)
    from pg_class c
    join pg_namespace n on n.oid = c.relnamespace
    where c.relkind = 'v'
      and not exists (select from pg_depend d where d.classid = 'pg_class'::regclass and d.objid = c.oid and d.deptype = 'e')
  ), versioned as (
    select *,
           substring(name from '^(.*)_v[0-9]{1,9}$') as base_name,
           substring(name from '_v([0-9]{1,9})$')::int as version
    from objects
    where schema_name in ('public') -- the schemas of the project
  ), latest as (
    select *, max(version) over (partition by schema_name, kind, base_name) as latest_version
    from versioned
    where version is not null
  )
  select string_agg(target, ', ') filter (where kind = 'v'),
         string_agg(target, ', ') filter (where kind <> 'v')
  into old_views, old_routines
  from latest
  where version < latest_version;

  -- views first: a view that calls an old function blocks its drop
  if old_views is not null then
    execute 'drop view ' || old_views;
  end if;
  if old_routines is not null then
    execute 'drop routine ' || old_routines;
  end if;
end $$;
```

- Kinds: procedures, functions (scalar and table-valued together) and views; on SQL Server also user-defined types (table types). Not sequences, synonyms, triggers, materialized views or PostgreSQL types. A version is compared within its kind only: a procedure `GetUser_v1` stays when `GetUser_v2` is a function, so drop it in a breaking script next to its file. The same for a kind the script does not cover, and for an object retired together with its file (no later version exists).
- Only the schemas listed in the script: objects that DBAs create outside DbLive in other schemas stay. PostgreSQL: functions and views of extensions are skipped (`uuid-ossp` installs `uuid_generate_v1` to `uuid_generate_v5` in `public`). `_v` is lower case on PostgreSQL (a quoted `"GetUser_V2"` does not match); on SQL Server the collation of the database decides.
- `N` is compared as a number, up to 9 digits: `_v10` is later than `_v9`.
- Order. SQL Server: views, then procedures, functions and types, one `drop` each, so a view `with schemabinding` goes before the function it uses and a procedure before its table type; old objects that use each other `with schemabinding` may not be dropped, and the script fails: `Cannot DROP VIEW 'dbo.VBase_v1' because it is being referenced by object 'VTop_v1'.` PostgreSQL: all old views in one `drop view`, then all old functions and procedures in one `drop routine`, so old objects that depend on each other in one statement do not block it; a function that returns the row type of an old view does.
- An object without a version name that uses an old version (a view that reads `users_v1`) blocks the drop on PostgreSQL: drop it in a breaking script that sorts before this one (by relative path, Section 6.1). On SQL Server a dependency without `schemabinding` does not block the drop, and the object fails when it is called. The SQL tests find such a call when they call the object: their new database has only the current versions.
- Idempotent: the script reads the catalog, so a second run and a new database find nothing to drop (`[SqlDeployFact]` runs it twice, Section 13.3). A SQL Server run that fails keeps the other drops, and the next breaking deployment finishes the job (not with `TransactionWrapLevel: Deployment`, which rolls them back); the PostgreSQL `do` block is one statement and is rolled back as a whole.
