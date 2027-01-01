
-- The order of the rows is not part of the contract: there is no "order by".
create or alter proc sales.GetOrdersByStatus
	@Status varchar(50)
as

	select OrderId, CustomerId, TotalAmount
	from dbo.Orders
	where Status = @Status

go
