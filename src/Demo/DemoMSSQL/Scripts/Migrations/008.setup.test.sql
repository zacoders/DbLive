/*
	The data of the tests of migration 008: 008.*.test.sql.
	Runs before the migration, on the tables as migrations 001-007 and their breaking scripts left them.
	Migration 002 inserts the admin with id 1, so the rows here have ids of their own.
*/
set identity_insert dbo.Users on;

-- Adding 5k users to test migration batches.
insert into dbo.Users ( UserId, Name )
select 1000 + s.Num, concat('User ', s.Num)
from ( select top(5000) row_number() over ( order by ( select null ) ) as Num
	   from sys.all_columns -- sys.columns has only about 1000 rows in a new database
	 ) s;

-- The users that the tests check by value. Their ids are the highest, so new users come right after them.
insert into dbo.Users ( UserId, Name )
values
	  ( 10001, 'Eve Adams' )
	, ( 10002, 'Bob Baker' )
	, ( 10003, 'Carl Adams' )
	, ( 10004, 'Dina Davis' )
	-- ids of 0 and below: a copy that starts from id 1 leaves them out
	, ( 0, 'Hugo Fisher' )
	, ( -1, 'Iris Fisher' )
	, ( -2, 'Jack Fisher' );

set identity_insert dbo.Users off;
