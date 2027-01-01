-- Arrange
set identity_insert dbo.Orders on;

insert into dbo.Orders ( OrderId, CustomerId, OrderDate, TotalAmount, Status )
values ( 1, 101, '2026-01-01', 100.00, 'Pending' )

set identity_insert dbo.Orders off;

set identity_insert dbo.OrderItems on;

insert into dbo.OrderItems ( OrderItemId, OrderId, ProductId, Quantity, PricePerUnit, TotalPrice )
values ( 10, 1, 201, 2, 50.00, 100.00 )

set identity_insert dbo.OrderItems off;

declare @OrderItems sales.SaveOrder_OrderItems

insert into @OrderItems ( ProductId, Quantity, PricePerUnit, TotalPrice )
values ( 201, 5, 50.00, 250.00 ) -- the same product, another quantity

-- Act
exec sales.SaveOrder
    @OrderId = 1
  , @CustomerId = 101
  , @OrderDate = '2026-01-01'
  , @TotalAmount = 250.00
  , @Status = 'Pending'
  , @OrderItems = @OrderItems

-- Assert

-- Actual
select OrderItemId, ProductId, Quantity
from dbo.OrderItems

select assert = 'rows'

-- Expected
-- the item is updated, not deleted and added again: that would give it a new id
select 10 as OrderItemId, 201 as ProductId, 5 as Quantity
