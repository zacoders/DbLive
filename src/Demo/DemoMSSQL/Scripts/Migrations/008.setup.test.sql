/*
	The data of the tests of migration 008: 008.*.test.sql.
	Runs before the migration, on the tables as migrations 001-007 and their breaking scripts left them.
	Migration 002 inserts the admin with id 1, so the rows here have ids of their own, and each test selects only them.
*/
set identity_insert dbo.Users on;

insert into dbo.Users ( UserId, Name )
values
	  ( 1001, 'Eve Adams' )
	, ( 1002, 'Bob Baker' )
	, ( 1003, 'Carl Adams' )
	, ( 1004, 'Dina Davis' )
	-- ids of 0 and below: a copy that starts from id 1 leaves them out
	, ( 0, 'Hugo Fisher' )
	, ( -1, 'Iris Fisher' )
	, ( -2, 'Jack Fisher' );

set identity_insert dbo.Users off;
