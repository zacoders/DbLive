
CREATE OR ALTER TRIGGER [Purchasing].[iPurchaseOrderDetail] ON [Purchasing].[PurchaseOrderDetail]
AFTER INSERT AS
BEGIN
    DECLARE @Count int;

    SET @Count = @@ROWCOUNT;
    IF @Count = 0
        RETURN;

    SET NOCOUNT ON;

    INSERT INTO [Production].[TransactionHistory]
        ([ProductID]
        ,[ReferenceOrderID]
        ,[ReferenceOrderLineID]
        ,[TransactionType]
        ,[TransactionDate]
        ,[Quantity]
        ,[ActualCost])
    SELECT
        inserted.[ProductID]
        ,inserted.[PurchaseOrderID]
        ,inserted.[PurchaseOrderDetailID]
        ,'P'
        ,GETDATE()
        ,inserted.[OrderQty]
        ,inserted.[UnitPrice]
    FROM inserted
        INNER JOIN [Purchasing].[PurchaseOrderHeader]
        ON inserted.[PurchaseOrderID] = [Purchasing].[PurchaseOrderHeader].[PurchaseOrderID];

    -- Update SubTotal in PurchaseOrderHeader record. Note that this causes the
    -- PurchaseOrderHeader trigger to fire which will update the RevisionNumber.
    UPDATE [Purchasing].[PurchaseOrderHeader]
    SET [Purchasing].[PurchaseOrderHeader].[SubTotal] =
        (SELECT SUM([Purchasing].[PurchaseOrderDetail].[LineTotal])
            FROM [Purchasing].[PurchaseOrderDetail]
            WHERE [Purchasing].[PurchaseOrderHeader].[PurchaseOrderID] = [Purchasing].[PurchaseOrderDetail].[PurchaseOrderID])
    WHERE [Purchasing].[PurchaseOrderHeader].[PurchaseOrderID] IN (SELECT inserted.[PurchaseOrderID] FROM inserted);
END;
GO
