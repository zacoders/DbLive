-- Act
-- the migration that adds the admin: Migrations/Old/002.migration.sql

-- Assert
declare @cnt int = (
	select count(*) 
	from dbo.Users 
	where Name = 'Admin'
)

-- using throw to indicate test failure
if @cnt != 1 throw 50000, 'Expected one admin user.', 0

select assert = 'no-error'
