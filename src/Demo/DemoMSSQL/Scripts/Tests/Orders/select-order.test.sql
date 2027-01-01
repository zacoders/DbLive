-- Arrange
-- three orders: setup.test.sql

-- Act / Assert
select OrderId from dbo.Orders

select assert = 'row-count=3'
