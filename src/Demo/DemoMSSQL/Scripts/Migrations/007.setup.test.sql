/*
	The data of the tests of migration 007: 007.*.test.sql.
	Runs before the migration, on the tables as migrations 001-006 and their breaking scripts left them.
	Migration 006 inserts the persons 1 to 3, so the rows here have ids of their own.
*/
set identity_insert dbo.Person on;

insert into dbo.Person ( PersonId, FirstName, LastName, PhoneNumber, CreatedUtc, ModifiedUtc )
values
	  ( 4, 'Eve', 'Adams', '+1-202-555-0101', '2026-01-02', '2026-01-02' )
	, ( 5, 'Bob', 'Baker', null, '2026-01-02', '2026-01-02' )
	-- a phone that two persons share
	, ( 6, 'Carl', 'Adams', '+1-202-555-0101', '2026-01-02', '2026-01-02' )
	, ( 7, 'Dina', 'Davis', '+1-202-555-0104', '2026-01-02', '2026-01-02' )
	-- ids of 0 and below: a copy that starts from id 1 leaves them out
	, ( 0, 'Hugo', 'Fisher', '+1-202-555-0105', '2026-01-02', '2026-01-02' )
	, ( -1, 'Iris', 'Fisher', '+1-202-555-0106', '2026-01-02', '2026-01-02' )
	, ( -2, 'Jack', 'Fisher', '+1-202-555-0107', '2026-01-02', '2026-01-02' );

-- Adding more persons to test migration batches.
insert into dbo.Person ( PersonId, FirstName, LastName, PhoneNumber, CreatedUtc, ModifiedUtc )
select 1000 + s.Num, 'Person', concat('Number ', s.Num), concat('phone-', s.Num), '2026-01-02', '2026-01-02'
from ( select top(5000) row_number() over ( order by ( select null ) ) as Num
	   from sys.all_columns -- sys.columns has only about 1000 rows in a new database
	 ) s;

set identity_insert dbo.Person off;
