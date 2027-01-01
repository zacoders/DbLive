/*
	An update of another column of dbo.Person does not touch the phones.
	The trigger that copies the phones back is off, so the old column has another phone here. With equal phones
	the test would pass also when every update of dbo.Person writes the old column over the new table.
*/

---------------------------------------------------------
-- Arrange
---------------------------------------------------------

-- person 10001: 007.setup.test.sql

-- the old column keeps +1-202-555-0101, the phone of the setup
disable trigger dbo.TMP_DataMigration_PersonPhones_To_Person on dbo.PersonPhones;

update dbo.PersonPhones set PhoneNumber = '+1-202-555-0121' where PersonId = 10001;

---------------------------------------------------------
-- Act
---------------------------------------------------------

update dbo.Person set LastName = 'Clark' where PersonId = 10001;

---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
select PhoneNumber
from dbo.PersonPhones
where PersonId = 10001;

select 'rows' as assert;

-- Expected
-- Not the phone of the old column
select '+1-202-555-0121' as PhoneNumber;
