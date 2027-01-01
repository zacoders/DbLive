-- Act / Assert
-- the tables of Migrations/003.orders.sql
select * from dbo.Orders
select * from dbo.OrderItems

-- no exceptions expected.
-- just checking tables exists and are selectable
select assert = 'no-error'
