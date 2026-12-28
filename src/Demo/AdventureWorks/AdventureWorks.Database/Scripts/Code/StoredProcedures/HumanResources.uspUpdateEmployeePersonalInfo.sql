

CREATE OR ALTER PROCEDURE [HumanResources].[uspUpdateEmployeePersonalInfo]
    @BusinessEntityID [int],
    @NationalIDNumber [nvarchar](15),
    @BirthDate [datetime],
    @MaritalStatus [nchar](1),
    @Gender [nchar](1)
WITH EXECUTE AS CALLER
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE [HumanResources].[Employee]
    SET [NationalIDNumber] = @NationalIDNumber
        ,[BirthDate] = @BirthDate
        ,[MaritalStatus] = @MaritalStatus
        ,[Gender] = @Gender
    WHERE [BusinessEntityID] = @BusinessEntityID;
END;
GO