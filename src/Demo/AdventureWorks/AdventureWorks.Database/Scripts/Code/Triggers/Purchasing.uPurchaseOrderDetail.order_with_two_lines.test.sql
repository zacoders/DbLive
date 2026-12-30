---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- order 1 and product 1: setup.test.sql

insert into Purchasing.PurchaseOrderDetail ( PurchaseOrderID, DueDate, OrderQty, ProductID, UnitPrice, ReceivedQty, RejectedQty )
values ( 1, '2030-01-01', 2, 1, 10, 0, 0 ) -- the line to change
     , ( 1, '2030-01-01', 5, 1, 20, 0, 0 ) -- not touched

delete from Production.TransactionHistory      -- the rows of the insert

---------------------------------------------------------
-- Act
---------------------------------------------------------
update Purchasing.PurchaseOrderDetail set OrderQty = 3 where PurchaseOrderID = 1 and UnitPrice = 10

---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
select h.SubTotal, t.TransactionType, t.Quantity, t.ActualCost
from Purchasing.PurchaseOrderHeader h
    join Production.TransactionHistory t on t.ReferenceOrderID = h.PurchaseOrderID
order by t.TransactionID

select 'rows' as assert

-- Expected: one row, for the changed line only. SubTotal has both lines: 3 * 10 + 5 * 20
select cast(130 as money) as SubTotal, 'P' as TransactionType, 3 as Quantity, cast(10 as money) as ActualCost
