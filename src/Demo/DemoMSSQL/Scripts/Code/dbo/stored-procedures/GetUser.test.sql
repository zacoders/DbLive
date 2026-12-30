-- Arrange
set identity_insert dbo.Users on;

insert into dbo.Users ( UserId, Name )
values ( 10, 'TestUser10' )

-- Act / Assert

-- Actual
exec dbo.GetUser2 @UserId = 10

select assert = 'rows'

-- Expected
select 10 as UserId, 'TestUser10' as Name
