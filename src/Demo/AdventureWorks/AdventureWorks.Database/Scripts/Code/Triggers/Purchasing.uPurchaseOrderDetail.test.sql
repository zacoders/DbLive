---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- order 1 and product 1: setup.test.sql

-- the line to change
insert into Purchasing.PurchaseOrderDetail ( PurchaseOrderID, DueDate, OrderQty, ProductID, UnitPrice, ReceivedQty, RejectedQty )
values ( 1, '2030-01-01', 2, 1, 10, 0, 0 )

---------------------------------------------------------
-- Act
---------------------------------------------------------
update Purchasing.PurchaseOrderDetail set OrderQty = 3 where PurchaseOrderID = 1

---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
select h.SubTotal, h.RevisionNumber, t.TransactionType, t.Quantity, t.ActualCost
from Purchasing.PurchaseOrderHeader h
    join Production.TransactionHistory t on t.ReferenceOrderID = h.PurchaseOrderID
order by t.TransactionID

select 'rows' as assert

-- Expected: the order is the same in both rows. SubTotal = 3 * 10. RevisionNumber was 0, the insert and the update add 1 each
select *
from ( values ( cast(30 as money), 2, 'P', 2, cast(10 as money) )      -- the insert of the arrange
            , ( cast(30 as money), 2, 'P', 3, cast(10 as money) )      -- the update
) t ( SubTotal, RevisionNumber, TransactionType, Quantity, ActualCost )
