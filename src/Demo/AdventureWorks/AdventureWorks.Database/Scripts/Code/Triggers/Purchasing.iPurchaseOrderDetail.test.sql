---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- order 1, without lines, and product 1: setup.test.sql


---------------------------------------------------------
-- Act
---------------------------------------------------------
insert into Purchasing.PurchaseOrderDetail ( PurchaseOrderID, DueDate, OrderQty, ProductID, UnitPrice, ReceivedQty, RejectedQty )
values ( 1, '2030-01-01', 2, 1, 10, 0, 0 )

---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
select h.SubTotal, h.RevisionNumber, t.TransactionType, t.Quantity, t.ActualCost
from Purchasing.PurchaseOrderHeader h
    join Production.TransactionHistory t on t.ReferenceOrderID = h.PurchaseOrderID
order by t.TransactionID

select 'rows' as assert

-- Expected: SubTotal = 2 * 10. RevisionNumber was 0, and the new SubTotal is a new revision. ActualCost is the price of one
select cast(20 as money) as SubTotal, 1 as RevisionNumber, 'P' as TransactionType, 2 as Quantity, cast(10 as money) as ActualCost
