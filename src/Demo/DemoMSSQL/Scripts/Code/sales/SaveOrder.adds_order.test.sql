-- Arrange
declare @OrderId int = null -- a new order

declare @OrderItems sales.SaveOrder_OrderItems

insert into @OrderItems ( ProductId, Quantity, PricePerUnit, TotalPrice )
values
    ( 201, 2, 50.00, 100.00 )
  , ( 202, 3, 25.00, 75.00 )

-- Act
exec sales.SaveOrder
    @OrderId = @OrderId output
  , @CustomerId = 101
  , @OrderDate = '2026-01-01'
  , @TotalAmount = 175.00
  , @Status = 'Pending'
  , @OrderItems = @OrderItems

-- Assert

-- Actual
select CustomerId, OrderDate, TotalAmount, Status
from dbo.Orders
where OrderId = @OrderId

select ProductId, Quantity, PricePerUnit, TotalPrice
from dbo.OrderItems
where OrderId = @OrderId

select assert = 'rows-unordered'

-- Expected
select 101 as CustomerId, cast('2026-01-01' as date) as OrderDate, 175.00 as TotalAmount, 'Pending' as Status

select ProductId, Quantity, PricePerUnit, TotalPrice
from (
    values ( 201, 2, 50.00, 100.00 )
         , ( 202, 3, 25.00, 75.00 )
) as t ( ProductId, Quantity, PricePerUnit, TotalPrice )
