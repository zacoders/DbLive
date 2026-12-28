

CREATE OR ALTER TRIGGER [Purchasing].[uPurchaseOrderHeader] ON [Purchasing].[PurchaseOrderHeader]
AFTER UPDATE AS
BEGIN
    DECLARE @Count int;

    SET @Count = @@ROWCOUNT;
    IF @Count = 0
        RETURN;

    SET NOCOUNT ON;

    -- Update RevisionNumber for modification of any field EXCEPT the Status.
    IF NOT UPDATE([Status])
    BEGIN
        UPDATE [Purchasing].[PurchaseOrderHeader]
        SET [Purchasing].[PurchaseOrderHeader].[RevisionNumber] =
            [Purchasing].[PurchaseOrderHeader].[RevisionNumber] + 1
        WHERE [Purchasing].[PurchaseOrderHeader].[PurchaseOrderID] IN
            (SELECT inserted.[PurchaseOrderID] FROM inserted);
    END;
END;
GO
