-- Act
insert into Purchasing.PurchaseOrderDetail ( PurchaseOrderID, DueDate, OrderQty, ProductID, UnitPrice, ReceivedQty, RejectedQty )
values ( 1, '2030-01-01', 2, 1, 10, 0, 0 )

select h.SubTotal, h.RevisionNumber, t.TransactionType, t.Quantity, t.ActualCost
from Purchasing.PurchaseOrderHeader h
    join Production.TransactionHistory t on t.ReferenceOrderID = h.PurchaseOrderID
order by t.TransactionID

-- Assert
select 'rows' as assert

select cast(20 as money) as SubTotal, 1 as RevisionNumber, 'P' as TransactionType, 2 as Quantity, cast(10 as money) as ActualCost
