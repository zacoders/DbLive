---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- employee 1: setup.test.sql

---------------------------------------------------------
-- Act
---------------------------------------------------------
-- every value but Gender differs from the setup
exec HumanResources.uspUpdateEmployeePersonalInfo
    @BusinessEntityID = 1
  , @NationalIDNumber = '200'
  , @BirthDate = '1981-02-03'
  , @MaritalStatus = 'M'
  , @Gender = 'F'

---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
select NationalIDNumber, BirthDate, MaritalStatus, Gender
from HumanResources.Employee
where BusinessEntityID = 1

select 'rows' as assert

-- Expected
select '200' as NationalIDNumber, cast('1981-02-03' as date) as BirthDate, 'M' as MaritalStatus, 'F' as Gender
