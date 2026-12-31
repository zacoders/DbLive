/*
	The previous version of the application still runs after the migration and writes the old column: the sync trigger of dbo.Person copies its changes
	to the new table. A test in Tests/ or Code/ cannot check it: it also runs after 007.breaking.sql, which drops the column.
	Here the phones of existing persons change. New persons: 007.old-app-inserts-are-synced.test.sql
*/

---------------------------------------------------------
-- Arrange
---------------------------------------------------------

-- phones that the new application added: the old one does not know them
insert into dbo.PersonPhones ( PersonId, PhoneNumber, IsPrimary, CreatedUtc, ModifiedUtc )
values
	  ( 10001, '+1-202-555-0102', 0, '2026-01-03', '2026-01-03' )
	, ( 10003, '+1-202-555-0103', 0, '2026-01-03', '2026-01-03' );


---------------------------------------------------------
-- Act
---------------------------------------------------------

update dbo.Person set PhoneNumber = '+1-202-555-0111' where PersonId = 10001; -- changed
update dbo.Person set PhoneNumber = '+1-202-555-0112' where PersonId = 10002; -- added
update dbo.Person set PhoneNumber = null where PersonId = 10003;              -- removed


---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
select PersonId, PhoneNumber, IsPrimary
from dbo.PersonPhones
where PersonId > 10000;

select 'rows-unordered' as assert;

-- Expected
select PersonId, PhoneNumber, cast(IsPrimary as bit) as IsPrimary
from ( values
	  ( 10001, '+1-202-555-0102', 0 ) -- not touched
	, ( 10001, '+1-202-555-0111', 1 ) -- changed
	, ( 10002, '+1-202-555-0112', 1 ) -- added
	, ( 10003, '+1-202-555-0103', 0 ) -- only the primary phone is removed
	, ( 10004, '+1-202-555-0104', 1 ) -- not touched
) v ( PersonId, PhoneNumber, IsPrimary );
