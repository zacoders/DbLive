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
	, ( 1004, 'Dina', 'Davis', '+1-202-555-0104', '2026-01-02', '2026-01-02' )
	-- ids of 0 and below: a copy that starts from id 1 leaves them out
	, ( 0, 'Hugo', 'Fisher', '+1-202-555-0105', '2026-01-02', '2026-01-02' )
	, ( -1, 'Iris', 'Fisher', '+1-202-555-0106', '2026-01-02', '2026-01-02' )
	, ( -2, 'Jack', 'Fisher', '+1-202-555-0107', '2026-01-02', '2026-01-02' );

set identity_insert dbo.Person off;
