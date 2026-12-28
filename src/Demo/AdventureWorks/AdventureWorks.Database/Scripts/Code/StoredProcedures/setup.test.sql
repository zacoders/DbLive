-- The employee of the tests: 1.

set identity_insert Person.BusinessEntity on
insert into Person.BusinessEntity ( BusinessEntityID ) values ( 1 )
set identity_insert Person.BusinessEntity off
go

insert into Person.Person ( BusinessEntityID, PersonType, FirstName, LastName )
values ( 1, 'EM', 'Ann', 'Smith' )
go

insert into HumanResources.Employee ( BusinessEntityID, NationalIDNumber, LoginID, JobTitle, BirthDate, MaritalStatus, Gender, HireDate )
values ( 1, '100', 'adventure-works\ann', 'Designer', '1980-01-01', 'S', 'F', '2020-01-01' )
go
