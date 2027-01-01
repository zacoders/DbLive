# Code Deployment

Code objects are the **interface** of the database: procedures, functions, views, triggers, and also schemas and other objects that can be (re)created at any time. Unlike migrations, code files are not versioned by name. A file holds the current definition of one object, and git keeps its history.

## How it works

- Every `*.sql` file under `Code` that is not a [test file](../project/structure.md#test-files) and not a [breaking script](breaking-changes.md#dropping-an-old-procedure-version) (`breaking.sql`, `*.breaking.sql`) is a code item, identified by its path relative to `Scripts`, ignoring case (for example `Code/dbo/GetUser.sql`).
- DbLive executes a code file when the database has no successful run of that path with the same content. Unchanged files are skipped and logged as `[hash match]`.
- A file is executed again when its content changes, when it is moved or renamed, and on every new database. A rename that changes only case (`GetUser.sql` to `getUser.sql`) is not a change. A file that DbLive 1.x deployed from a Windows checkout (CRLF line endings) runs once more after the upgrade to 2.0. **Code files must be re-runnable.**
- Code runs after migrations, so it can use the tables they create.
- A function that a table uses, in a check, a default or a computed column, is not code. It belongs to a migration, before the table, and changes together with the table: SQL Server does not alter it while the table uses it.
- A view is code. A view with an index (an indexed view of SQL Server) also stores rows, as a table does, so it belongs to a migration. See [Indexed views](#indexed-views).

| Engine | Re-runnable pattern |
|--------|---------------------|
| SQL Server | `create or alter proc / function / view / trigger` |
| PostgreSQL | `create or replace function / procedure / view / trigger` (a trigger: PostgreSQL 14) |

On PostgreSQL do not write `drop function` and `create function` in a code file:

- The drop removes the permissions of the function, and the new function has the default ones: every role may execute it, also when it is `security definer`. See [Permissions](#permissions).
- When a view uses the function, the drop fails with `cannot drop function ... because other objects depend on it`. A new database has nothing to drop, so the tests pass and the deployment to production fails.

`create or replace` cannot change the return type, the columns of `returns table` or the names of the parameters. With other parameters it creates a second function next to the old one, and a call that fits both fails: with `f(a int)` and `f(a int, b int default 0)` the call `f(1)` ends with `function f(integer) is not unique`. All of these are a new contract, so [give the function a new name](#versioned-interface).

On PostgreSQL write the body of a function or procedure as a string (`as $$ ... $$`) or, for one expression, as `return <expression>`. The SQL-standard body `begin atomic ... end` (PostgreSQL 14) cannot be deployed, in a code file or in any other script: Npgsql splits a script into statements at each `;` outside quotes, comments and parentheses, also inside that body. The file fails on every deployment with `42601: syntax error at end of input`, and DbLive adds a line that names `begin atomic` to the error. `pg_dump` scripts a function created with `begin atomic` with that body: rewrite it when you move existing functions into `Code`.

```sql
-- Code/dbo/GetUser.sql (SQL Server)
create or alter proc dbo.GetUser_v2
    @UserId int
as
    select UserId, Name
    from dbo.Users
    where UserId = @UserId
go
```

```sql
-- Code/schemas/sales.sql (SQL Server): schemas need an existence check
if schema_id('sales') is null
    exec('create schema sales');
```

## Code is never dropped

DbLive does not drop objects. When you delete a file, rename an object in its file, or move the file, the old object stays in the database. That is deliberate: old application instances may still call it, and DBAs may create objects outside DbLive. Remove superseded objects explicitly in a breaking script of the Code folder, next to the file ([Dropping an old procedure version](breaking-changes.md#dropping-an-old-procedure-version)):

```sql
-- Code/dbo/GetUser.breaking.sql
drop proc if exists dbo.GetUser_v1;
```

When code is deployed, the row of a file deleted from the project is marked `removed` in `dblive.code`. The log lists these files with the paths stored in `dblive.code`, in lower case (`code/dbo/getuser.sql`): the files are gone, so their real names are not known. If a later release brings the file back (a `git revert` of its deletion), it is executed again even if its content did not change, because the breaking phase may have dropped its object in between. So the object it creates is restored.

## Indexed views

A view without an index is only a query, so it is code. For a view with an index SQL Server stores the rows, as it does for a table. Create such a view in a migration, together with its indexes:

```sql
-- Migrations/015.user-totals.sql (SQL Server)
create view dbo.UserTotals
with schemabinding
as
    select UserId, sum(Total) as Total, count_big(*) as OrderCount
    from dbo.Orders
    group by UserId
go
create unique clustered index IX_UserTotals on dbo.UserTotals ( UserId )
go
```

To change the view, write a new migration with `create or alter view` and all its indexes: `create or alter view` drops the indexes of the view, also when its text is the same.

!!! warning "The index needs downtime"
    SQL Server cannot build the first index of a view online, on Enterprise edition either: `online = on` fails with `Cannot create a new clustered index on a view online.` (Msg 1967). Until the index is built and the migration commits, every write to the tables of the view waits, and so does every read of the view. Only reads of the tables go on. The build takes longer as the tables grow: on large tables plan a maintenance window, also for every later change of the view. Put nothing else into that migration.

In `Code` such a view causes trouble:

- **A file without the index** drops the index in production, without an error. Queries get slower, and one with `with (noexpand)` fails with Msg 8171.
- **A file with the index** builds it again, with the same locks, each time the file runs: on the first deployment to a database that has the view already, and after every edit, also of a comment. The build has to fit into `CodeItemTimeout`, 30 seconds by default.
- **The view can disappear.** To change a column that the view uses, a migration has to drop the view first (Msg 5074). The file of the view did not change, so DbLive does not run it again. A new database gets the view, so the tests pass.

## Versioned interface

When the contract of an object changes (parameters, result columns, meaning), keep the file and change the object name:

```sql
-- Code/dbo/GetUsers.sql, earlier commit
create or alter proc dbo.GetUsers_v1 as
    select UserId, Name from dbo.Users where Deleted = 0
go
```

```sql
-- Code/dbo/GetUsers.sql, this commit
create or alter proc dbo.GetUsers_v2 as
    select UserId, Name from dbo.Users where Deleted = 0 and Active = 1
go
```

```sql
-- Code/dbo/GetUsers.breaking.sql, this commit
drop proc if exists dbo.GetUsers_v1;
```

After deployment the database contains both versions: old application instances call `_v1`, new ones call `_v2`. The breaking phase drops `_v1` once the old application is gone (see [Dropping an old procedure version](breaking-changes.md#dropping-an-old-procedure-version)). Code is deployed by state: to make `_v1` the current version again, revert `GetUsers.sql` in git and deploy a new release; `_v2` stays. Not with [one script for all old versions](breaking-changes.md#one-script-for-all-old-versions): there, give the old contract the next number. See [Roll back a release](migrations.md#roll-back-a-release).

When only the implementation changes and the contract stays the same, keep the name: the object is redeployed and its callers do not notice. See [Database as a Service](../database-as-service.md#a-procedure-is-a-module-with-a-history) and [Zero-Downtime Deployment](zero-downtime.md).

## Permissions

Keep the permissions of the application in the scripts of the project. They are then in git next to the code they are for, and every new database has them, those of the tests too. Only the login of the application and its password stay outside: an administrator creates the login and adds it to the role.

The role is created in `BeforeDeploy`, which runs before the migrations and the code, so all of them can use it. The permissions differ: a procedure of SQL Server reads the tables of its owner without a check of the caller, a function of PostgreSQL runs with the permissions of its caller.

=== "SQL Server"

    ```sql
    -- BeforeDeploy/roles.sql
    if database_principal_id('sales_app') is null
        create role sales_app;
    ```

    The role needs no permissions on the tables. It may execute the code of a schema. This is granted once, in the migration that creates the schema, or in a new migration when the schema exists:

    ```sql
    -- Migrations/012.sales.sql
    create schema sales;
    go
    grant execute on schema::sales to sales_app;
    ```

    It also applies to the procedures and functions that you add to the schema later.

=== "PostgreSQL"

    The role needs permissions on the tables. One file has the role and its permissions:

    ```sql
    -- BeforeDeploy/permissions.sql
    --8<-- "src/Demo/Demo.PostgreSQL.Chinook/Scripts/BeforeDeploy/permissions.sql"
    ```

    - **Both statements are needed.** `grant ... on all tables` is for a database that has tables already. `alter default privileges` is for the tables that do not exist yet: PostgreSQL stores it, and every table that the same login creates in the schema later gets the permissions at once.
    - **Not in `AfterDeploy`**, which runs after the migrations: a new table could be without permissions until then. When a trigger of the migration writes to it, the writes of the running application fail with `42501: permission denied for table ...`.
    - `tables` means views too. Functions need no grant: every role may execute a new function.
    - An `identity` column needs nothing more. A `serial` column needs its sequence: `grant usage on all sequences in schema public to chinook_app;` and `alter default privileges in schema public grant usage on sequences to chinook_app;`.
    - A schema of your own, such as `sales`, does not exist when `BeforeDeploy` runs for the first time. Put `grant usage on schema sales to chinook_app;` and its `alter default privileges in schema sales ...` into the migration that creates it, right after `create schema`.
    - When the application may reach the tables only through functions, as on SQL Server, leave out the permissions on the tables and make every function `security definer set search_path = public, pg_temp`: it then runs with the permissions of the login that deploys, so take `execute` from `public`, as below.

    The tests run as a superuser, who may do everything. Only a test that calls the code as the application finds a missing permission:

    ```sql
    -- Tests/app_can_change_quantity.sql
    --8<-- "src/Demo/Demo.PostgreSQL.Chinook/Scripts/Tests/app_can_change_quantity.sql"
    ```

    When your tests run with a login that is not a superuser, it needs `grant chinook_app to current_user;` after `create role`.

**On one object** the permissions are given in its file, after the object. On PostgreSQL first take them from `public`, which means every role:

=== "SQL Server"

    ```sql
    -- Code/dbo/GetTotal.sql
    create or alter proc dbo.GetTotal
        @CustomerId int
    as
        select sum(Total) as Total from dbo.Invoice where CustomerId = @CustomerId
    go
    grant execute on dbo.GetTotal to sales_app;
    ```

=== "PostgreSQL"

    ```sql
    -- Code/get_total.sql
    create or replace function get_total(p_customer_id int)
    returns numeric
    language sql
    as $$
        select sum(i.total) from invoice i where i.customer_id = p_customer_id;
    $$;

    revoke execute on function get_total(int) from public;
    grant execute on function get_total(int) to chinook_app;
    ```

What is granted on one object stays when `create or alter` or `create or replace` changes it, but a new version, such as `GetUsers_v2`, is a new object without the permissions of `GetUsers_v1`.

The login that deploys must be allowed to create the role and to grant: on SQL Server add it to `db_securityadmin`; on PostgreSQL it needs the attribute `createrole`, and it can grant on the objects that it created: `grant ... on all tables` fails with `42501` when one of the tables belongs to another role.

## Order, parallelism and retries

- Subfolders listed in `CodeSubFoldersDeploymentOrder` are deployed first, one group after another, in the listed order: a group starts when the group before it has finished. Everything else forms the last group. Nested subfolders such as `"dbo/functions"` work with either `/` or `\`.
- Within a group, files are deployed in rounds. Up to `NumberOfThreadsForCodeDeploy` files (10 by default) of a round run in parallel. The files that failed are retried in the next round, which starts when every file of the round before has finished.
- Dependencies within a group therefore resolve themselves: a view that uses a function deployed later succeeds in the next round, even when the function takes long to deploy. A file that needs a file of a later group fails.
- When a round deploys no file, the files left fail for another reason than the order, and the deployment stops with `CodeDeploymentAggregateException`, which contains their SQL errors. There is no limit of attempts to configure: every round but the last deploys a file. Retries do not cover transient errors: a file that fails on a deadlock or a lock timeout is retried only when another file of its round succeeded.
- A file that ended the transaction it ran in with `COMMIT` or `ROLLBACK` is not retried, with every `TransactionWrapLevel`: it does so on every run. Neither is a SQL Server file that left a transaction open, `BEGIN TRANSACTION` without `COMMIT` (see [No transaction left open](migrations.md#no-transaction-left-open)): DbLive rolls back the transaction of the file, with `TransactionWrapLevel: Deployment` the deployment transaction. Nor is a SQL Server file that left `SHOWPLAN` on (see [NOEXEC and SHOWPLAN](migrations.md#noexec-and-showplan)) or did not go back from `EXECUTE AS` (see [EXECUTE AS and REVERT](migrations.md#execute-as-and-revert)), nor a SQL test [under a wrong name](../unit-testing/index.md#a-test-under-a-wrong-name). With `Deployment` DbLive rolls back the deployment transaction also when the file fails with an error inside a transaction it began (`begin tran; exec dbo.Missing;`): SQL Server cannot roll back the transaction of the file alone, so the file is not retried either (`Deploy code file error. File path: <path>. The file failed inside a transaction that it began, and DbLive rolled back the deployment transaction with it, so it is not retried.`).
- With `TransactionWrapLevel: Deployment`, a file whose error ended the deployment transaction is not retried: the deployment fails at once with the error of that file. On SQL Server most errors leave the transaction open, but any run-time error with `XACT_ABORT ON` rolls it back (a missing dependency included), and so do a failed conversion and a deadlock. Order dependencies with `CodeSubFoldersDeploymentOrder` there, and leave `set xact_abort on` out of code files: it applies to the rest of the file that sets it, not to the scripts after it. On PostgreSQL every error aborts the transaction, but each code file runs under a savepoint: a failed file is rolled back to it and retried, as without a transaction. On both, a broken connection and the end of `DeploymentTimeout` end the transaction too; after `DeploymentTimeout` the deployment fails with `ExecutionTimeoutException`, and the error of the file is inside it.

Use the ordering setting for objects that everything else depends on, so that the files that use them need no retry:

```json
{ "CodeSubFoldersDeploymentOrder": [ "schemas", "types" ] }
```

## Transactions and timeouts

Each code file runs in a transaction of its own, so it is applied as a whole or not at all. On SQL Server its `GO` batches run between `begin transaction` and `commit`, and a batch that fails rolls back the batches before it. On PostgreSQL the file is one command, which DbLive runs between `begin` and `commit` too. A file that ends this transaction itself with `COMMIT` or `ROLLBACK` fails at once and is not retried (`Deploy code file error. File path: <path>. The file ended its transaction, so it is not retried.`): what it ran after the end is rolled back, what its `COMMIT` committed stays. See [No COMMIT or ROLLBACK in a script](migrations.md#no-commit-or-rollback-in-a-script). The timeout is `CodeItemTimeout` (30 seconds by default) for the whole file, on SQL Server for all its `GO` batches together; the transaction has none of its own. A file that runs longer fails with `ExecutionTimeoutException` (`Execution Timeout Expired. The script ran longer than its timeout of 00:00:30.`), and none of its batches stays applied. See [Timeouts](../project/configuration.md#timeouts).

Statements that SQL Server does not allow in a transaction, such as `ALTER DATABASE` and full-text DDL, fail in a code file, and so do statements that PostgreSQL does not allow in a transaction block, such as `create index concurrently`, `vacuum`, or a `do` block or `call` that commits. Put them into a migration with `"TransactionWrapLevel": "None"` in its [item settings file](../project/configuration.md#item-settings). An `ALTER DATABASE` option that needs the database to itself, such as `READ_COMMITTED_SNAPSHOT`, also takes `WITH ROLLBACK IMMEDIATE`: see the same page.

In-Memory OLTP objects are the exception on SQL Server: a natively compiled procedure, function or trigger, or a memory-optimized table type, can be a code file. SQL Server does not allow their DDL in a transaction, so DbLive runs a file that has the word `native_compilation` or `memory_optimized` without a transaction of its own, as DbLive 1.5 ran every code file, and says so in the log. The word counts anywhere in the file, also in a comment, but only as a whole word: `is_memory_optimized` does not. The batches of such a file commit one by one, so keep the object alone in its file. When such a file fails in part, its row in `dblive.code` stays `applying`: the next deployment runs it again, also when its previous content comes back (`git revert`, a redeploy of the previous release), and that content restores the object. Write the file so that it runs again from any batch it stopped at (`create or alter`, `drop ... if exists`). A `drop` of such an object without either word, or DDL in dynamic SQL, still fails: keep the `drop` in the file that creates the object, or put it into a [breaking script](breaking-changes.md) of the Code folder. With `TransactionWrapLevel: Deployment` such a file fails, as before.

With `TransactionWrapLevel: Deployment`, code runs single-threaded inside the deployment transaction instead. On PostgreSQL a file then runs under a savepoint, and a failed attempt is rolled back to it. Each such savepoint is a subtransaction: a deployment that runs more than 64 code files (attempts included) in one transaction overflows the subtransaction cache of its session, and while it runs, other sessions on a busy server and its replicas check row visibility more slowly. On SQL Server see the retries above for the errors that end the transaction.

## Things to know

- **Manual changes are not detected.** If someone alters a procedure directly in the database, the file's checksum still matches and DbLive will not redeploy it. Change the file, or delete its row from `dblive.code`, to force a redeploy. Paths are stored there in lower case: `delete from dblive.code where relative_path = lower('Code/dbo/GetUser.sql');`.
- **A deployed object is not a working one.** SQL Server creates a procedure that reads a table that does not exist, and PostgreSQL a `plpgsql` function that reads a missing table or column. Give every object a [SQL test](../unit-testing/index.md#where-tests-live) that calls it.
- **One object per file** keeps redeployments small and errors easy to locate. On SQL Server, a file may contain several batches separated by `GO`.
- **Status** of every file is in `dblive.code` (`applied`, `applying`, or `removed` for a file no longer in the project), together with the breaking scripts of the Code folder (`item_type = 'breaking'`). Before the code files run, DbLive marks the rows of the changed files `applying`, and a successful run sets `applied`. A failed file writes nothing there: its row stays `applying`, with the checksum of its last success, and the next deployment runs the file again whatever its content, also after `git revert` or a redeploy of the previous release. A failed run may have changed the database: a file that committed before its row was written (a broken connection, a stopped process), an In-Memory OLTP file applied in part.
- **Errors** are in the exception and the log. The message of the `CodeDeploymentException` of a failed file names the file on its first line and holds the error of the server on the next lines, without stack traces. On SQL Server the line of an error counts from the start of its `GO` batch, and a line above the errors names the line of the file where the batch starts: `The batch starts at line 4 of the file.`
