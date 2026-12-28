-- Expect
-- The error reaches the caller: the procedure does not catch it.
select 'error' as expect, 'CK_Employee_HireDate' as message

-- Act
exec HumanResources.uspUpdateEmployeeLogin
    @BusinessEntityID = 1
  , @OrganizationNode = null
  , @LoginID = 'adventure-works\ann'
  , @JobTitle = 'Designer'
  , @HireDate = '1990-01-01'
  , @CurrentFlag = 1
