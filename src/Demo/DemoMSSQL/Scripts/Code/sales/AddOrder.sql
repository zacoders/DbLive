
-- Adds an order with one item.

create or alter proc sales.AddOrder
    @CustomerId int
  , @ProductId int
  , @Quantity int
  , @PricePerUnit decimal(10, 2)
as
    set nocount, xact_abort on;

    if @Quantity <= 0 throw 50010, 'Quantity must be positive.', 1;

    declare @OrderTotal decimal(19, 2) = cast(@Quantity as decimal(19, 2)) * @PricePerUnit;
    
    begin transaction;

        -- check limit before inserting; add customer-level locking if parallel calls happen.
        declare @openTotal decimal(19, 2) = (
            select coalesce(sum(TotalAmount), 0)
            from dbo.Orders
            where CustomerId = @CustomerId and Status = 'Pending'
        );

        if @openTotal + @OrderTotal > 10000
            throw 50011, 'The open orders of a customer must not exceed 10000.', 1;

        insert into dbo.Orders ( CustomerId, OrderDate, TotalAmount, Status )
        values ( @CustomerId, sysutcdatetime(), @OrderTotal, 'Pending' );

        insert into dbo.OrderItems ( OrderId, ProductId, Quantity, PricePerUnit, TotalPrice )
        values ( scope_identity(), @ProductId, @Quantity, @PricePerUnit, @OrderTotal );

    commit;
go
