# Add DbLive to an Existing Database

You have a production database and no scripts for it, or scripts that nobody trusts. This page turns its schema into one DbLive project. The project builds a new database for the tests, and its first deployment to production changes no table.

You do this once, so there is no command for it: export the schema, and sort the objects into two folders with a short script. An AI agent can write that script ([For AI agents](ai-agents.md)).

| Object | Goes to | Written as |
|--------|---------|------------|
| Tables with their indexes and constraints, schemas, types, sequences | `Migrations/`, the first migration | created only when missing |
| Functions that a table uses: in a check, a default, a computed column | `Migrations/`, before the tables | created only when missing |
| Indexed views (SQL Server) with their indexes | `Migrations/`, after the tables | created only when missing |
| All other procedures, functions, views, triggers | `Code/`, one file each | `create or alter`, `create or replace` |

A function that a table uses is a part of the table. SQL Server does not let you alter it while the table uses it, so it is not code. To find these functions, search the scripts of the tables and indexes for the names of all functions.

## 1. Create the project

Create a solution [with the template](gettingstarted.md#with-the-template). Then:

- delete the example scripts in `Migrations/`, `Code/` and `Tests/`, and keep `settings.json` with its [ProjectId](features/project-id.md);
- remove `CreateDbIfNotExists` from `Program.cs`: the production database exists, and a typo in its name must not create another one.

## 2. Export the schema

=== "SQL Server"

    ```bash
    dotnet tool install -g microsoft.sqlpackage
    sqlpackage /Action:Extract /SourceConnectionString:"<connection string>" /TargetFile:export /p:ExtractTarget=SchemaObjectType
    ```

    The folder `export` gets one file for each object, such as `dbo/Tables/Users.sql` and `dbo/StoredProcedures/GetUser.sql`. The file of a table also has its foreign keys, inside `create table`, and its indexes and triggers. Schemas, users and roles are in `Security/`. If you have a SQL project (`.sqlproj`) that matches production, use its files: they look the same.

=== "PostgreSQL"

    ```bash
    pg_dump --schema-only --no-owner --no-privileges -f export.sql "<connection string>"
    ```

    `pg_dump` takes a connection string of PostgreSQL, `host=... dbname=... user=...`, not the one of a .NET application.

    The file has a comment before each object that says what it is: `-- Name: users; Type: TABLE; Schema: public`. Do not copy the lines `\restrict` and `\unrestrict`, which only `psql` understands, and the `SET` lines between the objects.

Leave out:

- **Users, roles and permissions.** The first deployment does not need them: production has them, and `create or alter` and `create or replace` keep them, while a `drop` and `create` of a function does not. Afterwards add the roles and permissions of the application to the project ([Permissions](deployment/code.md#permissions)), so that a new database has them too. Users and their passwords stay outside.
- **The history table of your old migration tool**, such as `__EFMigrationsHistory` or `flyway_schema_history`.

## 3. Write the first migration

One file, for example `Migrations/001.baseline.sql` (later versions can be timestamps, which are greater than `001`), in this order: schemas, types and sequences, functions that tables use, tables, indexed views, foreign keys. Every object has a guard, so on production the migration finds everything and does nothing.

=== "SQL Server"

    ```sql
    if schema_id('sales') is null exec('create schema sales');
    go
    if type_id('dbo.IdList') is null
        create type dbo.IdList as table ( Id int primary key );
    go
    -- a check constraint of dbo.Users uses it
    if object_id('dbo.IsValidPhone') is null
        exec('create function dbo.IsValidPhone(@p varchar(20)) returns bit as
              begin return iif(@p like ''%[^0-9]%'', 0, 1) end');
    go
    if object_id('dbo.Users') is null
    begin
        create table dbo.Users
        (
            UserId int identity(1, 1) not null primary key,
            Name nvarchar(50) not null default (N''),
            Phone varchar(20) null,
            LastOrderId int null,
            constraint CK_Phone check (dbo.IsValidPhone(Phone) = 1)
        );
        create index IX_Users_Name on dbo.Users (Name);
    end
    go
    if object_id('sales.Orders') is null
    begin
        create table sales.Orders
        (
            OrderId int identity(1, 1) not null primary key,
            UserId int not null
        );
    end
    go

    -- all foreign keys, at the very end
    if not exists (select * from sys.foreign_key_columns
                   where parent_object_id = object_id('sales.Orders')
                     and col_name(parent_object_id, parent_column_id) = 'UserId')
        alter table sales.Orders add foreign key (UserId) references dbo.Users (UserId);
    go
    if not exists (select * from sys.foreign_key_columns
                   where parent_object_id = object_id('dbo.Users')
                     and col_name(parent_object_id, parent_column_id) = 'LastOrderId')
        alter table dbo.Users add constraint FK_Users_LastOrder
            foreign key (LastOrderId) references sales.Orders (OrderId);
    ```

=== "PostgreSQL"

    ```sql
    create schema if not exists sales;

    do $baseline$ begin
    if to_regtype('sales.order_status') is null then
        create type sales.order_status as enum ('new', 'paid');
    end if;
    end $baseline$;

    -- a check constraint of public.users uses it
    do $baseline$ begin
    if to_regprocedure('public.is_valid_phone(text)') is null then
        create function public.is_valid_phone(p text) returns boolean
            language sql immutable as $$ select p ~ '^[0-9]+$' $$;
    end if;
    end $baseline$;

    do $baseline$ begin
    if to_regclass('public.users') is null then
        create table public.users
        (
            user_id integer not null,
            name text not null,
            phone text,
            last_order_id integer,
            constraint ck_phone check (public.is_valid_phone(phone))
        );
        alter table public.users alter column user_id add generated by default as identity;
        alter table public.users add constraint users_pkey primary key (user_id);
        create index ix_users_name on public.users (name);
    end if;
    end $baseline$;

    do $baseline$ begin
    if to_regclass('sales.orders') is null then
        create table sales.orders
        (
            order_id integer not null,
            user_id integer not null,
            status sales.order_status not null default 'new'
        );
        alter table sales.orders add constraint orders_pkey primary key (order_id);
    end if;
    end $baseline$;

    -- all foreign keys, at the very end
    do $baseline$ begin
    if not exists (select from pg_constraint
                   where conrelid = 'sales.orders'::regclass and conname = 'orders_user_id_fkey') then
        alter table sales.orders add constraint orders_user_id_fkey
            foreign key (user_id) references public.users (user_id);
    end if;
    if not exists (select from pg_constraint
                   where conrelid = 'public.users'::regclass and conname = 'users_last_order_id_fkey') then
        alter table public.users add constraint users_last_order_id_fkey
            foreign key (last_order_id) references sales.orders (order_id);
    end if;
    end $baseline$;
    ```

- **One guard for a table with everything it has**: defaults, checks, keys, indexes and comments. On PostgreSQL also the sequence of a `serial` or identity column; a sequence of its own goes before the tables. Do not write a guard for each constraint by its name. SQL Server names a constraint without a name itself, `DF__Users__Name__4E88ABD4`, and differently in every database: on the next copy of the database the guard does not find it, and the script fails with `Column already has a DEFAULT bound to it.`
- **Foreign keys at the very end.** Take them out of the `create table` of the export. Then the order of the tables does not matter, and two tables can refer to each other. On SQL Server look for a foreign key by its column, as above: that also finds one without a name of its own.
- **An indexed view of SQL Server is here, not in `Code/`**, with one guard for the view and its indexes: `if object_id('dbo.UserTotals') is null begin exec('create view dbo.UserTotals with schemabinding as ...'); create unique clustered index ...; end`. To find these views, search the files in `Views/` of the export for `CREATE UNIQUE CLUSTERED INDEX`. As a file in `Code/` the first deployment would drop the index in production or build it again, and nobody can write to the tables of the view during the build ([Indexed views](deployment/code.md#indexed-views)).

## 4. Fill the Code folder

One file for each remaining procedure, function, view and trigger, such as `Code/dbo/GetUser.sql`, with `create or alter` or `create or replace` in place of `create`. The order of the files does not matter ([Code](deployment/code.md)).

PostgreSQL:

- Rewrite a body `begin atomic ... end` as `as $$ ... $$`: DbLive [cannot deploy it](deployment/code.md#how-it-works).
- `create or replace trigger` needs PostgreSQL 14. On 13 write `drop trigger if exists ... on ...;` and `create trigger`.

## 5. Build a new database

Run `dotnet test`. The [deployment test](unit-testing/deployment-tests.md) of the template builds a new database from the project, and fails when something that a table, a view or a table-valued function uses is missing from the scripts.

A view that reads another database fails here too, because the test server does not have that database. Create it, with the tables that the view reads, in a [fixture builder](unit-testing/index.md#1-a-fixture-builder) of your own.

## 6. Compare the new database with production

A guard checks that a table exists, not that it is the same. So compare the two schemas once: create an empty local database, deploy the project to it (the connection string is in `Program.cs`), export it as in step 2, and compare the exports.

=== "SQL Server"

    ```bash
    diff -r -b -x 'dblive*' export export-new
    ```

    `-b` hides the spaces that `create or alter` leaves in the text of a procedure, `create   procedure`. The names that SQL Server gives to constraints are not in the export.

=== "PostgreSQL"

    ```bash
    pg_dump --schema-only --no-owner --no-privileges --exclude-schema=dblive -f export-new.sql "host=localhost dbname=mydb user=postgres password=postgres"
    diff <(grep -v '^\\' export.sql | sort) <(grep -v '^\\' export-new.sql | sort)
    ```

    The connection string has the values of the one in `Program.cs`. That one is for Npgsql, and `pg_dump` rejects it: `invalid connection option "Host"`.

    `pg_dump` can write the same objects in another order, so the lines are sorted first.

Any other tool that compares schemas works too. Correct the scripts until only the differences that you made are left: the objects that you left out, and the bodies that you rewrote from `begin atomic`. The exports do not show permissions and the options of the database, such as its collation: check these yourself.

## 7. Write the simplest test for every object

A deployment does not show that the code works: both servers create a procedure that reads a missing table. Give every object in `Code/` a test that only runs it:

```sql
-- Code/dbo/GetUser.test.sql
exec dbo.GetUser @UserId = 1;
select 'no-error' as assert;
```

On PostgreSQL `select * from get_user(1);`, or `call` for a procedure. For a trigger write a statement that fires it. A function that you put in the migration gets its test in `Tests/`.

An agent writes 300 of these in one go. Each one that fails shows an object that is broken, needs rows, or reads another database. An object that is broken in production too: correct it, or leave its file out of the project, and drop it later. A test that fails also fails the deployment test. Write a test that checks [the rows](unit-testing/index.md#assertions) when you change an object for the first time.

## 8. Deploy

Deploy to a copy of production first, such as a restored backup, then to production. Export the schema of the copy before and after: the tables must be the same. The first deployment adds the `dblive` tables, runs the first migration, which finds every object, and runs every file in `Code/`.

**Export the code again right before the first deployment** if somebody may have changed it: the deployment replaces a procedure in production with the one in your file. From then on change the database only through the project.

## Several services with one database

Several services that each have migrations of their own for one shared database become **one project**:

- One first migration for each service: `001.orders.sql`, `002.billing.sql`. Put all foreign keys at the end of the last one, when all tables exist.
- One folder in `Code/` for each service: `Code/orders/`, `Code/billing/`.
- The services stop running migrations of their own.

Do not deploy a project for each service to the same database. The services share its tables, so they depend on each other in any case, and separate projects only hide it. One project, one database is what to aim for, and DbLive stops a second project in the same database ([ProjectId](features/project-id.md)).
