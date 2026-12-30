-- Every phone is moved as the primary one, also a phone that two persons share. A person without a phone gets no row.

---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- persons 1001-1004: 007.setup.test.sql

---------------------------------------------------------
-- Act
---------------------------------------------------------
-- 007.migration.sql


---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
select PersonId, PhoneNumber, IsPrimary
from dbo.PersonPhones
where PersonId > 1000;

select 'rows-unordered' as assert;

-- Expected
select PersonId, PhoneNumber, cast(IsPrimary as bit) as IsPrimary
from ( values
	  ( 1001, '+1-202-555-0101', 1 ) -- a phone that two persons share
	-- 1002 has no phone, so there is no row
	, ( 1003, '+1-202-555-0101', 1 ) -- a phone that two persons share
	, ( 1004, '+1-202-555-0104', 1 )
) v ( PersonId, PhoneNumber, IsPrimary );
