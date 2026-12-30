-- The copy goes through all persons, also from the second batch on, and those with an id of 0 or below.

---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- persons -2499 to 0: 007.setup.test.sql

---------------------------------------------------------
-- Act
---------------------------------------------------------
-- 007.migration.sql


---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
select count(*) as Phones, count(iif(PhoneNumber = concat('phone-', 1 - PersonId) and IsPrimary = 1, 1, null)) as Copied
from dbo.PersonPhones
where PersonId <= 0;

select 'rows' as assert;

-- Expected
select 2500 as Phones, 2500 as Copied;
