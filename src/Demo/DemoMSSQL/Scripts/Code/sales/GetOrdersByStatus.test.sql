
-- Arrange
set identity_insert dbo.Orders on;

insert into dbo.Orders ( OrderId, CustomerId, OrderDate, TotalAmount, Status )
values
    ( 1, 101, '2026-01-01', 150.00, 'TestStatus' )
  , ( 2, 102, '2026-01-02', 300.00, 'OtherStatus' )
  , ( 3, 103, '2026-01-03', 75.50, 'TestStatus' )

-- Act
exec sales.GetOrdersByStatus @Status = 'TestStatus'


-- Assert
-- The procedure promises no order, so the test must not depend on one: the expected rows are in another order here.
select assert = 'rows-unordered'

select OrderId, CustomerId, cast(TotalAmount as decimal(10, 2)) as TotalAmount
from (
    values ( 3, 103, 75.50 )
         , ( 1, 101, 150.00 )
) as t ( OrderId, CustomerId, TotalAmount )
