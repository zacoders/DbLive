/*
	The previous version of the application still runs after the migration. It knows only the old column: the sync trigger copies its changes
	to the new one. A test in Tests/ or Code/ cannot check it: it also runs after 008.breaking.sql, which drops the column.
*/

---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- users 2-5: 008.setup.test.sql, their names are copied by 008.migration.sql


---------------------------------------------------------
-- Act
---------------------------------------------------------

update dbo.Users set Name = 'Eve Clark' where UserId = 2; -- changed
update dbo.Users set Name = 'BOB BAKER' where UserId = 3; -- only the case changes

-- two names swapped in one statement
update dbo.Users set Name = iif(UserId = 4, 'Dina Davis', 'Carl Adams') where UserId in ( 4, 5 );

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
where UserId between 2 and 5 or UserId > 6000; -- 1001 to 6000: the generated users of the setup

select 'rows-unordered' as assert;

-- Expected
select UserId, Name, Name as FullName
from ( values
	  ( 2, 'Eve Clark' )     -- changed
	, ( 3, 'BOB BAKER' )     -- changed
	, ( 4, 'Dina Davis' )    -- swapped
	, ( 5, 'Carl Adams' )    -- swapped
	, ( 6001, 'Finn Evans' ) -- new user
	, ( 6002, 'Gina Evans' ) -- new user
) v ( UserId, Name );
