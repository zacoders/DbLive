-- Arrange
-- an open order: only the status Pending counts for the limit
insert into dbo.Orders ( CustomerId, OrderDate, TotalAmount, Status )
values ( 101, '2026-01-01', 9000.00, 'Pending' )

-- Expect
select 'error' as expect, 'The open orders of a customer must not exceed 10000.' as message

-- Act
-- 9000.00 + 1000.01 is over the limit of 10000 by 0.01
exec sales.AddOrder @CustomerId = 101, @ProductId = 201, @Quantity = 1, @PricePerUnit = 1000.01
