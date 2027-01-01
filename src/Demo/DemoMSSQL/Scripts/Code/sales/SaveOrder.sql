-- Saves an order with its items: adds a new order when @OrderId is null, otherwise updates the order with this id.
-- Data access only. The rules of an order (limits, prices, totals) belong to the application, which passes the result.

-- The type is a part of the contract of sales.SaveOrder, so it is created in the same file, and nothing else uses it.
-- "if ... is null": SQL Server has no "create or alter type", and a type cannot be dropped while a procedure uses it.
-- An edit of the columns does not reach a database that has the type. Other columns are a new contract: give a new name to both,
-- sales.SaveOrder2 and sales.SaveOrder2_OrderItems, and drop the old procedure, then its type, in SaveOrder.breaking.sql.
if type_id(N'sales.SaveOrder_OrderItems') is null
    create type sales.SaveOrder_OrderItems as table
    (
        ProductId int not null primary key -- one item per product: the procedure finds the item by it
      , Quantity int not null
      , PricePerUnit decimal(10, 2) not null
      , TotalPrice decimal(10, 2) not null
    );
go

create or alter proc sales.SaveOrder
    @OrderId int output
  , @CustomerId int
  , @OrderDate date
  , @TotalAmount decimal(10, 2)
  , @Status varchar(50)
  , @OrderItems sales.SaveOrder_OrderItems readonly
as
    set nocount, xact_abort on;

    begin transaction;

        if @OrderId is null
        begin
            insert into dbo.Orders ( CustomerId, OrderDate, TotalAmount, Status )
            values ( @CustomerId, @OrderDate, @TotalAmount, @Status );

            set @OrderId = scope_identity();
        end
        else
        begin
            update dbo.Orders
            set CustomerId = @CustomerId
              , OrderDate = @OrderDate
              , TotalAmount = @TotalAmount
              , Status = @Status
            where OrderId = @OrderId;

            if @@rowcount = 0 throw 50010, 'The order to save does not exist.', 1;
        end;

        -- The target is the items of this order only: "not matched by source" would delete the items of all other orders too.
        -- No "holdlock": the row of the order is locked above, so another call for the same order waits there.
        with ItemsOfOrder as (
            select OrderId, ProductId, Quantity, PricePerUnit, TotalPrice
            from dbo.OrderItems
            where OrderId = @OrderId
        )
        merge ItemsOfOrder as target
        using @OrderItems as source
        on target.ProductId = source.ProductId
        when matched then
            update set Quantity = source.Quantity
                     , PricePerUnit = source.PricePerUnit
                     , TotalPrice = source.TotalPrice
        when not matched by target then
            insert ( OrderId, ProductId, Quantity, PricePerUnit, TotalPrice )
            values ( @OrderId, source.ProductId, source.Quantity, source.PricePerUnit, source.TotalPrice )
        when not matched by source then
            delete;

    commit;
go
