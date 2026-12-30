-- Arrange
-- employee 1: setup.test.sql

-- Expect
-- The second statement of the transaction fails. "xact_abort on" rolls the transaction back, and the error reaches the caller.
select 'error' as expect, 'CK_EmployeePayHistory_Rate' as message

-- Act
exec HumanResources.uspUpdateEmployeeHireInfo
    @BusinessEntityID = 1
  , @JobTitle = 'Lead Designer'
  , @HireDate = '2021-02-03'
  , @RateChangeDate = '2021-02-03'
  , @Rate = 1 -- the lowest rate is 6.50
  , @PayFrequency = 2
  , @CurrentFlag = 1
