/*
	The new application adds users. It knows only the new column, while the previous version of the application, still running or back
	after a rollback, reads the old one: the sync trigger copies the names back.
	The names of existing users: 008.new-app-updates-are-synced.test.sql
*/

---------------------------------------------------------
-- Act
---------------------------------------------------------

-- two new users in one statement: Name gets its temporary default, which has to be another one in every row because of IDX_Users_Name
declare @NewUsers table ( UserId int, FullName nvarchar(128) );

insert into dbo.Users ( FullName )
output inserted.UserId, inserted.FullName into @NewUsers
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
select UserId, FullName as Name, FullName
from @NewUsers;
