---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- employee 1, without a pay history: setup.test.sql


---------------------------------------------------------
-- Act
---------------------------------------------------------

exec HumanResources.uspUpdateEmployeeHireInfo
    @BusinessEntityID = 1
  , @JobTitle = 'Lead Designer'
  , @HireDate = '2021-02-03'
  , @RateChangeDate = '2021-02-03'
  , @Rate = 50
  , @PayFrequency = 2
  , @CurrentFlag = 1

---------------------------------------------------------
-- Assert
---------------------------------------------------------
-- the procedure writes both tables

-- Actual
select e.JobTitle, e.HireDate, h.RateChangeDate, h.Rate, h.PayFrequency
from HumanResources.Employee e
    join HumanResources.EmployeePayHistory h on h.BusinessEntityID = e.BusinessEntityID
where e.BusinessEntityID = 1

select 'rows' as assert

-- Expected
select 'Lead Designer' as JobTitle, cast('2021-02-03' as date) as HireDate, cast('2021-02-03' as datetime) as RateChangeDate, cast(50 as money) as Rate, 2 as PayFrequency
