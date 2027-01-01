-- A data rule: a user must have a name.

-- Expect: the error of the act, stated before it. The message is a part of its text, here the name of the constraint.
select 'error' as expect, 'CK_Users_Name' as message;

-- Act
insert into dbo.Users ( Name ) values ( N'' );
