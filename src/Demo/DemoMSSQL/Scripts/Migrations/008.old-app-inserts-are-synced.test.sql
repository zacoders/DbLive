/*
	The previous version of the application still runs after the migration and adds users. It knows only the old column: the sync trigger
	copies the names to the new one.
	The names of existing users: 008.old-app-updates-are-synced.test.sql
*/

---------------------------------------------------------
-- Act
---------------------------------------------------------

-- two new users in one statement: without the filter of UX_Users_FullName it fails, because both have no FullName until the trigger runs
declare @NewUsers table ( UserId int, Name nvarchar(128) );

insert into dbo.Users ( Name )
output inserted.UserId, inserted.Name into @NewUsers
values ( 'Finn Evans' ), ( 'Gina Evans' );


---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
select UserId, Name, FullName
from dbo.Users
where UserId in ( select UserId from @NewUsers );

select 'rows-unordered' as assert;

-- Expected
select UserId, Name, Name as FullName
from @NewUsers;
