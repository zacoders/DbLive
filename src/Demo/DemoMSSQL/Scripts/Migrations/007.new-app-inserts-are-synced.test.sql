/*
	The new application adds persons, and their phones to the new table, while the previous version of the application, still running
	or back after a rollback, reads the old column: the sync trigger of dbo.PersonPhones copies the primary phones back.
	The phones of existing persons: 007.new-app-updates-are-synced.test.sql
*/

---------------------------------------------------------
-- Act
---------------------------------------------------------

-- two new persons in one statement, their phones in the next one: a trigger that handles one row at a time loses the second phone
declare @NewPersons table ( PersonId int, FirstName nvarchar(128) );

insert into dbo.Person ( FirstName, LastName, CreatedUtc, ModifiedUtc )
output inserted.PersonId, inserted.FirstName into @NewPersons
values
	  ( 'Finn', 'Evans', '2026-01-03', '2026-01-03' )
	, ( 'Gina', 'Evans', '2026-01-03', '2026-01-03' );

insert into dbo.PersonPhones ( PersonId, PhoneNumber, IsPrimary, CreatedUtc, ModifiedUtc )
select PersonId, iif(FirstName = 'Finn', '+1-202-555-0125', '+1-202-555-0126'), 1, '2026-01-03', '2026-01-03'
from @NewPersons;


---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
select p.PersonId, p.PhoneNumber as OldColumn, pp.PhoneNumber, pp.IsPrimary
from dbo.Person p
	left join dbo.PersonPhones pp on pp.PersonId = p.PersonId
where p.FirstName in ( 'Finn', 'Gina' );

select 'rows-unordered' as assert;

-- Expected
select n.PersonId, v.OldColumn, v.PhoneNumber, cast(1 as bit) as IsPrimary
from @NewPersons n
	join ( values
		  ( 'Finn', '+1-202-555-0125', '+1-202-555-0125' )
		, ( 'Gina', '+1-202-555-0126', '+1-202-555-0126' )
	) v ( FirstName, OldColumn, PhoneNumber ) on v.FirstName = n.FirstName;
