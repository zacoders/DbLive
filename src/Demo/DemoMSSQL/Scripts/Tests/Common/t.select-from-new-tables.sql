
-- Arrange


-- Act
select * from dbo.Orders
select * from dbo.OrderItems


-- Assert
-- no exceptions expected.
-- just checking tables exists and are selectable
select assert = 'no-error'
