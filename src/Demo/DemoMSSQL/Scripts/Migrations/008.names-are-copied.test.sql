-- The copy goes through all users, also those with an id of 0 or below.

---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- users -2 to 0 and 1001 to 1004: 008.setup.test.sql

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
where UserId <= 0 or UserId > 1000;

select 'rows-unordered' as assert;

-- Expected
select UserId, Name, Name as FullName
from ( values
	  ( -2, 'Jack Fisher' )
	, ( -1, 'Iris Fisher' )
	, ( 0, 'Hugo Fisher' )
	, ( 1001, 'Eve Adams' )
	, ( 1002, 'Bob Baker' )
	, ( 1003, 'Carl Adams' )
	, ( 1004, 'Dina Davis' )
) v ( UserId, Name );
