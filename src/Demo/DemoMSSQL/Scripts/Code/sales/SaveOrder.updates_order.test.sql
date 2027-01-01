---------------------------------------------------------
-- Arrange
---------------------------------------------------------
set identity_insert dbo.Orders on;

insert into dbo.Orders ( OrderId, CustomerId, OrderDate, TotalAmount, Status )
values
    ( 1, 101, '2026-01-01', 175.00, 'Pending' )
  , ( 2, 102, '2026-01-02', 150.00, 'Pending' ) -- another order: the procedure must not touch it

set identity_insert dbo.Orders off;

insert into dbo.OrderItems ( OrderId, ProductId, Quantity, PricePerUnit, TotalPrice )
values
    ( 1, 201, 2, 50.00, 100.00 )
  , ( 1, 202, 3, 25.00, 75.00 )
  , ( 2, 203, 1, 150.00, 150.00 )

declare @OrderItems sales.SaveOrder_OrderItems

-- 202 is not in the list any more
insert into @OrderItems ( ProductId, Quantity, PricePerUnit, TotalPrice )
values
    ( 201, 5, 50.00, 250.00 ) -- another quantity
  , ( 204, 1, 75.00, 75.00 )  -- new


---------------------------------------------------------
-- Act
---------------------------------------------------------
exec sales.SaveOrder
    @OrderId = 1
  , @CustomerId = 101
  , @OrderDate = '2026-01-03'
  , @TotalAmount = 325.00
  , @Status = 'Paid'
  , @OrderItems = @OrderItems


---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
select OrderId, CustomerId, OrderDate, TotalAmount, Status
from dbo.Orders

select OrderId, ProductId, Quantity, PricePerUnit, TotalPrice
from dbo.OrderItems

select assert = 'rows-unordered'

-- Expected
select OrderId, CustomerId, cast(OrderDate as date) as OrderDate, TotalAmount, Status
from (
    values ( 1, 101, '2026-01-03', 325.00, 'Paid' )
         , ( 2, 102, '2026-01-02', 150.00, 'Pending' ) -- another order
) as t ( OrderId, CustomerId, OrderDate, TotalAmount, Status )

select OrderId, ProductId, Quantity, PricePerUnit, TotalPrice
from (
    values ( 1, 201, 5, 50.00, 250.00 )  -- another quantity
         , ( 1, 204, 1, 75.00, 75.00 )   -- new
         , ( 2, 203, 1, 150.00, 150.00 ) -- another order
) as t ( OrderId, ProductId, Quantity, PricePerUnit, TotalPrice )
