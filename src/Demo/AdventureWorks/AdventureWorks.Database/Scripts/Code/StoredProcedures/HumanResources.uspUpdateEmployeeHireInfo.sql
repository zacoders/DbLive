
CREATE OR ALTER PROCEDURE [HumanResources].[uspUpdateEmployeeHireInfo]
    @BusinessEntityID [int],
    @JobTitle [nvarchar](50),
    @HireDate [datetime],
    @RateChangeDate [datetime],
    @Rate [money],
    @PayFrequency [tinyint],
    @CurrentFlag [dbo].[Flag]
WITH EXECUTE AS CALLER
AS
BEGIN
    SET NOCOUNT, XACT_ABORT ON;

    BEGIN TRANSACTION;

    UPDATE [HumanResources].[Employee]
    SET [JobTitle] = @JobTitle
        ,[HireDate] = @HireDate
        ,[CurrentFlag] = @CurrentFlag
    WHERE [BusinessEntityID] = @BusinessEntityID;

    INSERT INTO [HumanResources].[EmployeePayHistory]
        ([BusinessEntityID]
        ,[RateChangeDate]
        ,[Rate]
        ,[PayFrequency])
    VALUES (@BusinessEntityID, @RateChangeDate, @Rate, @PayFrequency);

    COMMIT TRANSACTION;
END;
GO