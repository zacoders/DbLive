-- Arrange
-- order 1: setup.test.sql

-- Act / Assert
-- "output" returns a row for each changed order
update dbo.Orders
set Status = 'Shipped'
output inserted.OrderID
where OrderID = 1

select assert = 'row-count=1'
