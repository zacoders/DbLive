-- The copy goes through all users: all of its batches, also those with an id of 0 or below.

---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- users -2 to 5 and 1001 to 6000: 008.setup.test.sql, only the admin with id 1 is from migration 002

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
where UserId <= 1000;

-- the generated users: counted, not listed
select count(*) as Users, count(iif(FullName = concat('User ', UserId - 1000), 1, null)) as Copied
from dbo.Users
where UserId > 1000;

select 'rows-unordered' as assert;

-- Expected
select UserId, Name, Name as FullName
from ( values
	  ( -2, 'Jack Fisher' )
	, ( -1, 'Iris Fisher' )
	, ( 0, 'Hugo Fisher' )
	, ( 1, 'Admin' )
	, ( 2, 'Eve Adams' )
	, ( 3, 'Bob Baker' )
	, ( 4, 'Carl Adams' )
	, ( 5, 'Dina Davis' )
) v ( UserId, Name );

select 5000 as Users, 5000 as Copied;
