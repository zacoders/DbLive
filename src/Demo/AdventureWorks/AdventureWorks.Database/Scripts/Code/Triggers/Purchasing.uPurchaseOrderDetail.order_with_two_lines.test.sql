---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- order 1 and product 1: setup.test.sql

insert into Purchasing.PurchaseOrderDetail ( PurchaseOrderID, DueDate, OrderQty, ProductID, UnitPrice, ReceivedQty, RejectedQty )
values ( 1, '2030-01-01', 2, 1, 10, 0, 0 ) -- the line to change
     , ( 1, '2030-01-01', 5, 1, 20, 0, 0 ) -- not touched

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

select 'rows-unordered' as assert

-- Expected: the update adds one row, for the changed line only. SubTotal has both lines: 3 * 10 + 5 * 20
select *
from ( values ( cast(130 as money), 'P', 2, cast(10 as money) )      -- the insert of the arrange
            , ( cast(130 as money), 'P', 5, cast(20 as money) )      -- the insert of the arrange
            , ( cast(130 as money), 'P', 3, cast(10 as money) )      -- the update
) t ( SubTotal, TransactionType, Quantity, ActualCost )
