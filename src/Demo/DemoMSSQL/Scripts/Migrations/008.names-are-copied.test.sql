-- The copy goes through all users: all of its batches, also those with an id of 0 or below.

---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- the users of 008.setup.test.sql, and the admin of migration 002

---------------------------------------------------------
-- Act
---------------------------------------------------------
-- 008.migration.sql


---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
select UserId, Name, FullName
from dbo.Users
where Name not like 'User %';

-- the generated users: counted, not listed
select count(*) as Users, count(iif(FullName = Name, 1, null)) as Copied
from dbo.Users
where Name like 'User %';

select 'rows-unordered' as assert;

-- Expected
select UserId, Name, Name as FullName
from ( values
	  ( -2, 'Jack Fisher' )
	, ( -1, 'Iris Fisher' )
	, ( 0, 'Hugo Fisher' )
	, ( 1, 'Admin' )
	, ( 10001, 'Eve Adams' )
	, ( 10002, 'Bob Baker' )
	, ( 10003, 'Carl Adams' )
	, ( 10004, 'Dina Davis' )
) v ( UserId, Name );

select 5000 as Users, 5000 as Copied;
