-- Arrange
set identity_insert dbo.Users on;

insert into dbo.Users ( UserId, Name )
values ( 10, 'TestUser10' )

-- Act / Assert
exec dbo.GetUser2 @UserId = 10

select assert = 'has-rows'
