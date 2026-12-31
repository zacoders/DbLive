/*
	The previous version of the application still runs after the migration and deletes a person. It does not know the new table:
	the foreign key of dbo.PersonPhones deletes the phones of the person, on delete cascade.
*/

---------------------------------------------------------
-- Arrange
---------------------------------------------------------

-- person 10001 and the primary phone: 007.setup.test.sql

-- the second phone, which the new application added
insert into dbo.PersonPhones ( PersonId, PhoneNumber, IsPrimary, CreatedUtc, ModifiedUtc )
values ( 10001, '+1-202-555-0102', 0, '2026-01-03', '2026-01-03' );


---------------------------------------------------------
-- Act
---------------------------------------------------------

delete from dbo.Person where PersonId = 10001;


---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
select PersonId, PhoneNumber, IsPrimary
from dbo.PersonPhones
where PersonId = 10001;

-- Expected: no phone is left
select 'empty' as assert;
