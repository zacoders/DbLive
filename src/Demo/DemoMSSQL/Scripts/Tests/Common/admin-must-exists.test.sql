-- Act
-- the migration that adds the admin: Migrations/Old/002.migration.sql. Migrations/008.migration.sql copies the name to FullName

-- Assert
declare @cnt int = (
	select count(*) 
	from dbo.Users 
	where FullName = 'Admin'
)

-- using throw to indicate test failure
if @cnt != 1 throw 50000, 'Expected one admin user.', 0

select assert = 'no-error'
