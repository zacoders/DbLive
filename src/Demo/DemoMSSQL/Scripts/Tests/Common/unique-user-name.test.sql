-- Arrange
-- a name that no other user has, so this insert does not fail
declare @DupUserName nvarchar(255) = newid()

insert into dbo.Users ( Name )
values ( @DupUserName )

-- Expect
-- the name of the violated constraint or unique index is a part of the text of the error
select 'error' as expect, 'IDX_Users_Name' as message

-- Act
-- the same name again
insert into dbo.Users ( Name )
values ( @DupUserName )
