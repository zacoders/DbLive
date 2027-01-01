-- Every procedure, function, view and trigger still compiles: the columns that it names exist.
-- A breaking script can drop a column that a procedure still reads, and SQL Server does not complain until the procedure is called.
-- Nothing is executed, so the test needs no parameters, and it checks the branches that no other test runs.
-- Not found: a missing table, function or procedure that a procedure names, dynamic SQL, wrong parameters of a called procedure,
-- a missing column in a statement with a temporary table, a missing column in a function that a table uses.
-- So it does not replace the tests that call the objects.

-- Arrange
declare @Errors nvarchar(2048) = '' -- the longest message that "throw" takes

declare @ObjectType nvarchar(60), @FullName nvarchar(300)

declare modules cursor local static for
    select o.type_desc, concat(quotename(s.name), '.', quotename(o.name))
    from sys.sql_modules m
        join sys.objects o on o.object_id = m.object_id
        join sys.schemas s on s.schema_id = o.schema_id
    where m.is_schema_bound = 0 -- SQL Server does not let anyone drop a column that a schema-bound object uses
        and o.type not in ('D', 'R') -- the objects of "create default" and "create rule": sp_refreshsqlmodule does not know them
        and not exists ( -- a function in a check, a default or a computed column: SQL Server does not let sp_refreshsqlmodule alter it
            select *
            from sys.sql_expression_dependencies d
            where d.referenced_id = m.object_id
                and d.is_schema_bound_reference = 1
        )

-- Act
open modules
fetch next from modules into @ObjectType, @FullName

while @@fetch_status = 0
begin
    begin try
        -- compiles the object again
        exec sys.sp_refreshsqlmodule @FullName
    end try
    begin catch
        set @Errors += concat(char(10), @ObjectType, ' ', @FullName, ': ', error_message())
    end catch

    fetch next from modules into @ObjectType, @FullName
end

-- Assert
-- "throw", not a result set with "empty": a failed sp_refreshsqlmodule rolls back the transaction of the test,
-- and then DbLive reports the rollback instead of the rows
if @Errors <> '' throw 50000, @Errors, 0

select assert = 'no-error'
