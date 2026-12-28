-- Expect
select 'error' as expect, 'CK_Employee_MaritalStatus' as message

-- Act
exec HumanResources.uspUpdateEmployeePersonalInfo
    @BusinessEntityID = 1
  , @NationalIDNumber = '100'
  , @BirthDate = '1980-01-01'
  , @MaritalStatus = 'X'
  , @Gender = 'F'
