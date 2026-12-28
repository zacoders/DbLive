-- Arrange
insert into Purchasing.PurchaseOrderDetail ( PurchaseOrderID, DueDate, OrderQty, ProductID, UnitPrice, ReceivedQty, RejectedQty )
values ( 1, '2030-01-01', 2, 1, 10, 0, 0 )
     , ( 1, '2030-01-01', 5, 1, 20, 0, 0 )

delete from Production.TransactionHistory      -- the rows of the insert

-- Act
update Purchasing.PurchaseOrderDetail set OrderQty = 3 where PurchaseOrderID = 1 and UnitPrice = 10

select h.SubTotal, t.TransactionType, t.Quantity, t.ActualCost
from Purchasing.PurchaseOrderHeader h
    join Production.TransactionHistory t on t.ReferenceOrderID = h.PurchaseOrderID
order by t.TransactionID

-- Assert
select 'rows' as assert

-- One row, for the changed line only
select cast(130 as money) as SubTotal, 'P' as TransactionType, 3 as Quantity, cast(10 as money) as ActualCost
