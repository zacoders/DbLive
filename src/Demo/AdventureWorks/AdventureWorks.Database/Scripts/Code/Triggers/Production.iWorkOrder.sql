
CREATE OR ALTER TRIGGER [Production].[iWorkOrder] ON [Production].[WorkOrder]
AFTER INSERT AS
BEGIN
    DECLARE @Count int;

    SET @Count = @@ROWCOUNT;
    IF @Count = 0
        RETURN;

    SET NOCOUNT ON;

    INSERT INTO [Production].[TransactionHistory](
        [ProductID]
        ,[ReferenceOrderID]
        ,[TransactionType]
        ,[TransactionDate]
        ,[Quantity]
        ,[ActualCost])
    SELECT
        inserted.[ProductID]
        ,inserted.[WorkOrderID]
        ,'W'
        ,GETDATE()
        ,inserted.[OrderQty]
        ,0
    FROM inserted;
END;
GO