-- Arrange
set identity_insert dbo.Users on;

insert into dbo.Users ( UserId, FullName )
values ( 10, 'TestUser10' )

-- Act / Assert
exec dbo.GetUser3 @UserId = 10

select assert = 'has-rows'
