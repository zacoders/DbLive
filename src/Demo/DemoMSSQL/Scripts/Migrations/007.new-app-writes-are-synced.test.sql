/*
	The new application writes the new table, while the previous version of the application, still running or back after a rollback,
	reads the old column: the sync trigger of dbo.PersonPhones copies the changes of the primary phone back.
*/

---------------------------------------------------------
-- Arrange
---------------------------------------------------------

-- persons 4-7: 007.setup.test.sql, their phones are moved by 007.migration.sql


---------------------------------------------------------
-- Act
---------------------------------------------------------

-- changed
update dbo.PersonPhones set PhoneNumber = '+1-202-555-0121' where PersonId = 4 and IsPrimary = 1;

-- added
insert into dbo.PersonPhones ( PersonId, PhoneNumber, IsPrimary, CreatedUtc, ModifiedUtc )
values ( 5, '+1-202-555-0122', 1, '2026-01-03', '2026-01-03' );

-- removed
delete from dbo.PersonPhones where PersonId = 6 and IsPrimary = 1;

-- a second phone, which becomes the primary one
insert into dbo.PersonPhones ( PersonId, PhoneNumber, IsPrimary, CreatedUtc, ModifiedUtc )
values ( 7, '+1-202-555-0124', 0, '2026-01-03', '2026-01-03' );

update dbo.PersonPhones set IsPrimary = 1 - IsPrimary where PersonId = 7;

-- two new persons in one statement, their phones in the next one: a trigger that handles one row at a time loses the second phone
insert into dbo.Person ( FirstName, LastName, CreatedUtc, ModifiedUtc )
values
	  ( 'Finn', 'Evans', '2026-01-03', '2026-01-03' )
	, ( 'Gina', 'Evans', '2026-01-03', '2026-01-03' );

insert into dbo.PersonPhones ( PersonId, PhoneNumber, IsPrimary, CreatedUtc, ModifiedUtc )
values
	  ( 8, '+1-202-555-0125', 1, '2026-01-03', '2026-01-03' )
	, ( 9, '+1-202-555-0126', 1, '2026-01-03', '2026-01-03' );

-- another column of the persons: the phones stay as they are
update dbo.Person set LastName = 'Clark' where PersonId between 4 and 1000;


---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
select p.PersonId, p.PhoneNumber as OldColumn, pp.PhoneNumber, pp.IsPrimary
from dbo.Person p
	left join dbo.PersonPhones pp on pp.PersonId = p.PersonId
where p.PersonId between 4 and 1000;

select 'rows-unordered' as assert;

-- Expected
select PersonId, OldColumn, PhoneNumber, cast(IsPrimary as bit) as IsPrimary
from ( values
	  ( 4, '+1-202-555-0121', '+1-202-555-0121', 1 ) -- changed
	, ( 5, '+1-202-555-0122', '+1-202-555-0122', 1 ) -- added
	, ( 6, null, null, null )                        -- removed
	, ( 7, '+1-202-555-0124', '+1-202-555-0104', 0 ) -- the first phone, not the primary one any more
	, ( 7, '+1-202-555-0124', '+1-202-555-0124', 1 ) -- the second phone, which became the primary one
	, ( 8, '+1-202-555-0125', '+1-202-555-0125', 1 ) -- new person
	, ( 9, '+1-202-555-0126', '+1-202-555-0126', 1 ) -- new person
) v ( PersonId, OldColumn, PhoneNumber, IsPrimary );
