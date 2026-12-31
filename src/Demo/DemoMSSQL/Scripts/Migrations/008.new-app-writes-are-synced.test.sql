/*
	The new application knows only the new column, while the previous version of the application, still running or back after a rollback,
	reads the old one: the sync trigger copies the changes back.
*/

---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- users 1001-1004: 008.setup.test.sql, their names are copied by 008.migration.sql


---------------------------------------------------------
-- Act
---------------------------------------------------------

update dbo.Users set FullName = 'Eve Clark' where UserId = 1001; -- changed
update dbo.Users set FullName = 'BOB BAKER' where UserId = 1002; -- only the case changes

-- two names swapped in one statement
update dbo.Users set FullName = iif(UserId = 1003, 'Dina Davis', 'Carl Adams') where UserId in ( 1003, 1004 );

-- two new users in one statement: Name gets its temporary default, which has to be another one in every row because of IDX_Users_Name
insert into dbo.Users ( FullName )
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
select UserId, FullName as Name, FullName
from ( values
	  ( 1001, 'Eve Clark' )  -- changed
	, ( 1002, 'BOB BAKER' )  -- changed
	, ( 1003, 'Dina Davis' ) -- swapped
	, ( 1004, 'Carl Adams' ) -- swapped
	, ( 1005, 'Finn Evans' ) -- new user
	, ( 1006, 'Gina Evans' ) -- new user
) v ( UserId, FullName );
