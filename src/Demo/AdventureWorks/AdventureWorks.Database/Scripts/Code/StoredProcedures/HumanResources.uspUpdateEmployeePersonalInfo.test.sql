-- Act
exec HumanResources.uspUpdateEmployeePersonalInfo
    @BusinessEntityID = 1
  , @NationalIDNumber = '200'
  , @BirthDate = '1981-02-03'
  , @MaritalStatus = 'M'
  , @Gender = 'F'

select NationalIDNumber, BirthDate, MaritalStatus, Gender
from HumanResources.Employee
where BusinessEntityID = 1

-- Assert
select 'rows' as assert

select '200' as NationalIDNumber, cast('1981-02-03' as date) as BirthDate, 'M' as MaritalStatus, 'F' as Gender
