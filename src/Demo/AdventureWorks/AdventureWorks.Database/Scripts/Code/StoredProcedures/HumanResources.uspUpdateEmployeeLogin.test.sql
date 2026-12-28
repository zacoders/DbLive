-- Act
exec HumanResources.uspUpdateEmployeeLogin
    @BusinessEntityID = 1
  , @OrganizationNode = null
  , @LoginID = 'adventure-works\ann1'
  , @JobTitle = 'Lead Designer'
  , @HireDate = '2021-02-03'
  , @CurrentFlag = 0

select LoginID, JobTitle, HireDate, CurrentFlag
from HumanResources.Employee
where BusinessEntityID = 1

-- Assert
select 'rows' as assert

select 'adventure-works\ann1' as LoginID, 'Lead Designer' as JobTitle, cast('2021-02-03' as date) as HireDate, cast(0 as bit) as CurrentFlag
