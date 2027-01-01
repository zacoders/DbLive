-- Arrange
-- a user that the procedure must not return
set identity_insert dbo.Users on;

insert into dbo.Users ( UserId, FullName )
values ( 10, 'TestUser10' )

-- Act / Assert
exec dbo.GetUser3 @UserId = -999 -- no user has this id

select assert = 'row-count=0'
