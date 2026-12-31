-- Every phone is moved as the primary one, from all batches of the copy, also a phone that two persons share,
-- and the phone of a person with an id of 0 or below.
-- A person without a phone gets no row.

---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- the persons of 007.setup.test.sql, and those of migration 006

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
where PhoneNumber not like 'phone-%';

-- the generated persons: counted, not listed
select count(*) as Phones, count(iif(PhoneNumber = concat('phone-', PersonId) and IsPrimary = 1, 1, null)) as Moved
from dbo.PersonPhones
where PhoneNumber like 'phone-%';

select 'rows-unordered' as assert;

-- Expected
select PersonId, PhoneNumber, cast(IsPrimary as bit) as IsPrimary
from ( values
	  ( -2, '+1-202-555-0107', 1 )
	, ( -1, '+1-202-555-0106', 1 )
	, ( 0, '+1-202-555-0105', 1 )
	, ( 1, '+1-202-555-0143', 1 )
	-- 2 has no phone, so there is no row
	, ( 3, '+44 7700 900123', 1 )
	, ( 10001, '+1-202-555-0101', 1 ) -- a phone that two persons share
	-- 10002 has no phone, so there is no row
	, ( 10003, '+1-202-555-0101', 1 ) -- a phone that two persons share
	, ( 10004, '+1-202-555-0104', 1 )
) v ( PersonId, PhoneNumber, IsPrimary );

select 5000 as Phones, 5000 as Moved;
