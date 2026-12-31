/*
	The previous version of the application still runs after the migration. It knows only the old column: the sync trigger copies its changes
	to the new one. A test in Tests/ or Code/ cannot check it: it also runs after 008.breaking.sql, which drops the column.
*/

---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- users 1001-1004: 008.setup.test.sql, their names are copied by 008.migration.sql


---------------------------------------------------------
-- Act
---------------------------------------------------------

update dbo.Users set Name = 'Eve Clark' where UserId = 1001; -- changed
update dbo.Users set Name = 'BOB BAKER' where UserId = 1002; -- only the case changes

-- two names swapped in one statement
update dbo.Users set Name = iif(UserId = 1003, 'Dina Davis', 'Carl Adams') where UserId in ( 1003, 1004 );

-- two new users in one statement: without the filter of UX_Users_FullName it fails, because both have no FullName until the trigger runs
insert into dbo.Users ( Name )
values ( 'Finn Evans' ), ( 'Gina Evans' );


---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
-- The binary collation: the names are compared with their case
select UserId, Name collate Latin1_General_BIN2 as Name, FullName collate Latin1_General_BIN2 as FullName
from dbo.Users
where UserId > 1000;

select 'rows-unordered' as assert;

-- Expected
select UserId, Name, Name as FullName
from ( values
	  ( 1001, 'Eve Clark' )  -- changed
	, ( 1002, 'BOB BAKER' )  -- changed
	, ( 1003, 'Dina Davis' ) -- swapped
	, ( 1004, 'Carl Adams' ) -- swapped
	, ( 1005, 'Finn Evans' ) -- new user
	, ( 1006, 'Gina Evans' ) -- new user
) v ( UserId, Name );
