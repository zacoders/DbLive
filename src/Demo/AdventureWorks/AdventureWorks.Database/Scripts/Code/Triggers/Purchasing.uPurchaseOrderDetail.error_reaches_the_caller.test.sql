---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- order 1 and product 1: setup.test.sql

-- the line to change
insert into Purchasing.PurchaseOrderDetail ( PurchaseOrderID, DueDate, OrderQty, ProductID, UnitPrice, ReceivedQty, RejectedQty )
values ( 1, '2030-01-01', 2, 1, 10, 0, 0 )

-- RevisionNumber is a tinyint: the next change of the order fails in the trigger that adds 1 to it.
-- With Status in the same update that trigger does nothing.
update Purchasing.PurchaseOrderHeader 
set RevisionNumber = 255
  , Status = 2 
where PurchaseOrderID = 1

---------------------------------------------------------
-- Expect
---------------------------------------------------------
select 'error' as expect, 'Arithmetic overflow error for data type tinyint, value = 256.' as message

---------------------------------------------------------
-- Act
---------------------------------------------------------
-- the trigger of the line writes SubTotal of the order, and that fires the trigger of the order
update Purchasing.PurchaseOrderDetail 
set OrderQty = 3 
where PurchaseOrderID = 1
