/*
	An application that may only execute the procedures of the database writes a phone. The sync triggers run with its permissions:
	object_id() of a trigger is null for it, so a trigger that finds the other one by its name does not see it, and the two call
	each other until the write fails (Msg 217).
*/

-- Arrange
create user TestApplication without login;

exec ( 'create proc dbo.TestSetPrimaryPhone @PersonId int, @PhoneNumber varchar(32) as
	update dbo.PersonPhones set PhoneNumber = @PhoneNumber where PersonId = @PersonId and IsPrimary = 1' );

grant execute on dbo.TestSetPrimaryPhone to TestApplication;

-- Act
execute as user = 'TestApplication';
exec dbo.TestSetPrimaryPhone @PersonId = 1001, @PhoneNumber = '+1-202-555-0121';
revert;

select p.PhoneNumber as OldColumn, pp.PhoneNumber
from dbo.Person p
	join dbo.PersonPhones pp on pp.PersonId = p.PersonId
where p.PersonId = 1001;

-- Assert
select 'rows' as assert;

select '+1-202-555-0121' as OldColumn, '+1-202-555-0121' as PhoneNumber;
