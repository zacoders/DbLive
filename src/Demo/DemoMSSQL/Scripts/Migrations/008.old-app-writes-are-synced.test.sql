/*
	The previous version of the application still runs after the migration. It knows only the old column: the sync trigger copies its changes
	to the new one. A test in Tests/ or Code/ cannot check it: it also runs after 008.breaking.sql, which drops the column.
*/

---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- users 10001-10004: 008.setup.test.sql, their names are copied by 008.migration.sql


---------------------------------------------------------
-- Act
---------------------------------------------------------

update dbo.Users set Name = 'Eve Clark' where UserId = 10001; -- changed
update dbo.Users set Name = 'BOB BAKER' where UserId = 10002; -- only the case changes

-- two names swapped in one statement
update dbo.Users set Name = iif(UserId = 10003, 'Dina Davis', 'Carl Adams') where UserId in ( 10003, 10004 );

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
where UserId > 10000;

select 'rows-unordered' as assert;

-- Expected
select UserId, Name, Name as FullName
from ( values
	  ( 10001, 'Eve Clark' )  -- changed
	, ( 10002, 'BOB BAKER' )  -- changed
	, ( 10003, 'Dina Davis' ) -- swapped
	, ( 10004, 'Carl Adams' ) -- swapped
	, ( 10005, 'Finn Evans' ) -- new user
	, ( 10006, 'Gina Evans' ) -- new user
) v ( UserId, Name );
