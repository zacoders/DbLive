/*
	The data of the tests of migration 007: 007.*.test.sql.
	Runs before the migration, on the tables as migrations 001-006 and their breaking scripts left them.
	Migration 006 inserts persons too, so the rows here have ids of their own, and each test selects only them.
*/
set identity_insert dbo.Person on;

insert into dbo.Person ( PersonId, FirstName, LastName, PhoneNumber, CreatedUtc, ModifiedUtc )
values
	  ( 1001, 'Eve', 'Adams', '+1-202-555-0101', '2026-01-02', '2026-01-02' )
	, ( 1002, 'Bob', 'Baker', null, '2026-01-02', '2026-01-02' )
	-- a phone that two persons share
	, ( 1003, 'Carl', 'Adams', '+1-202-555-0101', '2026-01-02', '2026-01-02' )
	, ( 1004, 'Dina', 'Davis', '+1-202-555-0104', '2026-01-02', '2026-01-02' );

-- more persons than two batches of the copy, with ids 0 and below
insert into dbo.Person ( PersonId, FirstName, LastName, PhoneNumber, CreatedUtc, ModifiedUtc )
select 1 - n, 'Batch', 'Person', concat('phone-', n), '2026-01-02', '2026-01-02'
from ( select top ( 2500 ) row_number() over ( order by ( select null ) ) as n from sys.all_columns ) s;

set identity_insert dbo.Person off;
