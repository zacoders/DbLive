-- Act
update Purchasing.PurchaseOrderHeader set Freight = 5 where PurchaseOrderID = 1    -- a new revision
update Purchasing.PurchaseOrderHeader set Status = 2 where PurchaseOrderID = 1     -- not a new revision

select RevisionNumber, Status, Freight
from Purchasing.PurchaseOrderHeader
where PurchaseOrderID = 1

-- Assert
select 'rows' as assert

select 1 as RevisionNumber, 2 as Status, cast(5 as money) as Freight
