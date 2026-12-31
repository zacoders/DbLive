/*
	The new application knows only the new column, while the previous version of the application, still running or back after a rollback,
	reads the old one: the sync trigger copies the changes back.
*/

---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- users 2-5: 008.setup.test.sql, their names are copied by 008.migration.sql


---------------------------------------------------------
-- Act
---------------------------------------------------------

update dbo.Users set FullName = 'Eve Clark' where UserId = 2; -- changed
update dbo.Users set FullName = 'BOB BAKER' where UserId = 3; -- only the case changes

-- two names swapped in one statement
update dbo.Users set FullName = iif(UserId = 4, 'Dina Davis', 'Carl Adams') where UserId in ( 4, 5 );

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
where UserId between 2 and 5 or UserId > 6000; -- 1001 to 6000: the generated users of the setup

select 'rows-unordered' as assert;

-- Expected
select UserId, FullName as Name, FullName
from ( values
	  ( 2, 'Eve Clark' )     -- changed
	, ( 3, 'BOB BAKER' )     -- changed
	, ( 4, 'Dina Davis' )    -- swapped
	, ( 5, 'Carl Adams' )    -- swapped
	, ( 6001, 'Finn Evans' ) -- new user
	, ( 6002, 'Gina Evans' ) -- new user
) v ( UserId, FullName );
