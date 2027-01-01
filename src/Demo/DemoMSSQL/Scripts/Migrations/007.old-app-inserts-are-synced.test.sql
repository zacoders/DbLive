/*
	The previous version of the application still runs after the migration and adds persons with a phone in the old column: the sync trigger
	of dbo.Person copies the phones to the new table.
	The phones of existing persons: 007.old-app-updates-are-synced.test.sql
*/

---------------------------------------------------------
-- Act
---------------------------------------------------------

-- two new persons in one statement, a trigger that handles one row at a time loses the second phone
declare @NewPersons table ( PersonId int, PhoneNumber varchar(32) );

insert into dbo.Person ( FirstName, LastName, PhoneNumber, CreatedUtc, ModifiedUtc )
output inserted.PersonId, inserted.PhoneNumber into @NewPersons
values
	  ( 'Finn', 'Evans', '+1-202-555-0115', '2026-01-03', '2026-01-03' )
	, ( 'Gina', 'Evans', '+1-202-555-0116', '2026-01-03', '2026-01-03' );


---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
select PersonId, PhoneNumber, IsPrimary
from dbo.PersonPhones
where PersonId in ( select PersonId from @NewPersons );

select 'rows-unordered' as assert;

-- Expected
select PersonId, PhoneNumber, cast(1 as bit) as IsPrimary
from @NewPersons;
