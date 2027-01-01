

CREATE OR ALTER PROCEDURE [HumanResources].[uspUpdateEmployeeLogin]
    @BusinessEntityID [int],
    @OrganizationNode [hierarchyid],
    @LoginID [nvarchar](256),
    @JobTitle [nvarchar](50),
    @HireDate [datetime],
    @CurrentFlag [dbo].[Flag]
WITH EXECUTE AS CALLER
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE [HumanResources].[Employee]
    SET [OrganizationNode] = @OrganizationNode
        ,[LoginID] = @LoginID
        ,[JobTitle] = @JobTitle
        ,[HireDate] = @HireDate
        ,[CurrentFlag] = @CurrentFlag
    WHERE [BusinessEntityID] = @BusinessEntityID;
END;
GO