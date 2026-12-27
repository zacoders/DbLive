/*
	An update of another column of dbo.Person does not touch the phones.
	The trigger that copies the phones back is off, so the old column has another phone here. With equal phones
	the test would pass also when every update of dbo.Person writes the old column over the new table.
*/

-- Arrange
disable trigger dbo.TMP_DataMigration_PersonPhones_To_Person on dbo.PersonPhones;

update dbo.PersonPhones set PhoneNumber = '+1-202-555-0121' where PersonId = 1001;

-- Act
update dbo.Person set LastName = 'Clark' where PersonId = 1001;

select PhoneNumber
from dbo.PersonPhones
where PersonId = 1001;

-- Assert
select 'rows' as assert;

select '+1-202-555-0121' as PhoneNumber;
