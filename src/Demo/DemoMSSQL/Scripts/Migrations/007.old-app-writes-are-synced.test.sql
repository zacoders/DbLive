/*
	The previous version of the application still runs after the migration and writes the old column: the sync trigger of dbo.Person copies its changes
	to the new table. A test in Tests/ or Code/ cannot check it: it also runs after 007.breaking.sql, which drops the column.
*/

---------------------------------------------------------
-- Arrange
---------------------------------------------------------

-- phones that the new application added: the old one does not know them
insert into dbo.PersonPhones ( PersonId, PhoneNumber, IsPrimary, CreatedUtc, ModifiedUtc )
values
	  ( 4, '+1-202-555-0102', 0, '2026-01-03', '2026-01-03' )
	, ( 6, '+1-202-555-0103', 0, '2026-01-03', '2026-01-03' );


---------------------------------------------------------
-- Act
---------------------------------------------------------

update dbo.Person set PhoneNumber = '+1-202-555-0111' where PersonId = 4; -- changed
update dbo.Person set PhoneNumber = '+1-202-555-0112' where PersonId = 5; -- added
update dbo.Person set PhoneNumber = null where PersonId = 6;              -- removed

-- two new persons in one statement, a trigger that handles one row at a time loses the second phone
insert into dbo.Person ( FirstName, LastName, PhoneNumber, CreatedUtc, ModifiedUtc )
values
	  ( 'Finn', 'Evans', '+1-202-555-0115', '2026-01-03', '2026-01-03' )
	, ( 'Gina', 'Evans', '+1-202-555-0116', '2026-01-03', '2026-01-03' );


---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
select PersonId, PhoneNumber, IsPrimary
from dbo.PersonPhones
where PersonId between 4 and 1000;

select 'rows-unordered' as assert;

-- Expected
select PersonId, PhoneNumber, cast(IsPrimary as bit) as IsPrimary
from ( values
	  ( 4, '+1-202-555-0102', 0 ) -- not touched
	, ( 4, '+1-202-555-0111', 1 ) -- changed
	, ( 5, '+1-202-555-0112', 1 ) -- added
	, ( 6, '+1-202-555-0103', 0 ) -- only the primary phone is removed
	, ( 7, '+1-202-555-0104', 1 ) -- not touched
	, ( 8, '+1-202-555-0115', 1 ) -- new person
	, ( 9, '+1-202-555-0116', 1 ) -- new person
) v ( PersonId, PhoneNumber, IsPrimary );
