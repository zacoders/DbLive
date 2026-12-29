/*
	The previous version of the application still runs after the migration and writes the old column: the sync trigger of dbo.Person copies its changes
	to the new table. A test in Tests/ or Code/ cannot check it: it also runs after 007.breaking.sql, which drops the column.
*/

-- Arrange: a phone that the new application added
insert into dbo.PersonPhones ( PersonId, PhoneNumber, IsPrimary, CreatedUtc, ModifiedUtc )
values ( 1001, '+1-202-555-0102', 0, '2026-01-03', '2026-01-03' );

-- Act: a changed, an added and a removed phone
update dbo.Person set PhoneNumber = '+1-202-555-0111' where PersonId = 1001;
update dbo.Person set PhoneNumber = '+1-202-555-0112' where PersonId = 1002;
update dbo.Person set PhoneNumber = null where PersonId = 1003;

-- Act: two new persons in one statement, a trigger that handles one row at a time loses the second phone
insert into dbo.Person ( FirstName, LastName, PhoneNumber, CreatedUtc, ModifiedUtc )
values
	  ( 'Finn', 'Evans', '+1-202-555-0115', '2026-01-03', '2026-01-03' )
	, ( 'Gina', 'Evans', '+1-202-555-0116', '2026-01-03', '2026-01-03' );

select PersonId, PhoneNumber, IsPrimary
from dbo.PersonPhones
where PersonId > 1000;

-- Assert
select 'rows-unordered' as assert;

select PersonId, PhoneNumber, cast(IsPrimary as bit) as IsPrimary
from ( values
	  ( 1001, '+1-202-555-0102', 0 )
	, ( 1001, '+1-202-555-0111', 1 )
	, ( 1002, '+1-202-555-0112', 1 )
	, ( 1004, '+1-202-555-0104', 1 )
	, ( 1005, '+1-202-555-0115', 1 )
	, ( 1006, '+1-202-555-0116', 1 )
) v ( PersonId, PhoneNumber, IsPrimary );
