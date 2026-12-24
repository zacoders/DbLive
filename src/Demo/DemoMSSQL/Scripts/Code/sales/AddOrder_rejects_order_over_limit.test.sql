
-- Arrange
insert into dbo.Orders ( CustomerId, OrderDate, TotalAmount, Status )
values ( 101, '2026-01-01', 9000.00, 'Pending' )


-- Expect
select 'error' as expect, 'The open orders of a customer must not exceed 10000.' as message


-- Act
exec sales.AddOrder @CustomerId = 101, @ProductId = 201, @Quantity = 1, @PricePerUnit = 1000.01
