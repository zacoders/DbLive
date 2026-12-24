
-- Arrange
declare @DupUserName nvarchar(255) = newid()

insert into dbo.Users ( Name )
values ( @DupUserName )


-- Expect
-- the name of the violated constraint or unique index is a part of the text of the error
select 'error' as expect, 'IDX_Users_Name' as message


-- Act
insert into dbo.Users ( Name )
values ( @DupUserName )
