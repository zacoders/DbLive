/*
	The new application knows only the new column, while the previous version of the application, still running or back after a rollback,
	reads the old one: the sync trigger copies the changes back.
*/

---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- users 10001-10004: 008.setup.test.sql, their names are copied by 008.migration.sql


---------------------------------------------------------
-- Act
---------------------------------------------------------

update dbo.Users set FullName = 'Eve Clark' where UserId = 10001; -- changed
update dbo.Users set FullName = 'BOB BAKER' where UserId = 10002; -- only the case changes

-- two names swapped in one statement
update dbo.Users set FullName = iif(UserId = 10003, 'Dina Davis', 'Carl Adams') where UserId in ( 10003, 10004 );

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
where UserId > 10000;

select 'rows-unordered' as assert;

-- Expected
select UserId, FullName as Name, FullName
from ( values
	  ( 10001, 'Eve Clark' )  -- changed
	, ( 10002, 'BOB BAKER' )  -- changed
	, ( 10003, 'Dina Davis' ) -- swapped
	, ( 10004, 'Carl Adams' ) -- swapped
	, ( 10005, 'Finn Evans' ) -- new user
	, ( 10006, 'Gina Evans' ) -- new user
) v ( UserId, FullName );
