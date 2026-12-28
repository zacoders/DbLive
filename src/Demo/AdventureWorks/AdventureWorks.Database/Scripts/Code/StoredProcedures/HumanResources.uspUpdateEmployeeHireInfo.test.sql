-- Act
exec HumanResources.uspUpdateEmployeeHireInfo
    @BusinessEntityID = 1
  , @JobTitle = 'Lead Designer'
  , @HireDate = '2021-02-03'
  , @RateChangeDate = '2021-02-03'
  , @Rate = 50
  , @PayFrequency = 2
  , @CurrentFlag = 1

select e.JobTitle, e.HireDate, h.RateChangeDate, h.Rate, h.PayFrequency
from HumanResources.Employee e
    join HumanResources.EmployeePayHistory h on h.BusinessEntityID = e.BusinessEntityID
where e.BusinessEntityID = 1

-- Assert
select 'rows' as assert

select 'Lead Designer' as JobTitle, cast('2021-02-03' as date) as HireDate, cast('2021-02-03' as datetime) as RateChangeDate, cast(50 as money) as Rate, 2 as PayFrequency
