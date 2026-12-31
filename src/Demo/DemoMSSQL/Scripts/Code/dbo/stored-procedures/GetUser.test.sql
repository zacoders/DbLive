-- Arrange
set identity_insert dbo.Users on;

insert into dbo.Users ( UserId, FullName )
values ( 10, 'TestUser10' )

-- Act / Assert

-- Actual
exec dbo.GetUser3 @UserId = 10

select assert = 'rows'

-- Expected
select 10 as UserId, 'TestUser10' as FullName
