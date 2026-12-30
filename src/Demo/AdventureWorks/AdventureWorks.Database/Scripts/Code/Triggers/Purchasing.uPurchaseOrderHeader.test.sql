---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- order 1: setup.test.sql

---------------------------------------------------------
-- Act
---------------------------------------------------------
update Purchasing.PurchaseOrderHeader set Freight = 5 where PurchaseOrderID = 1    -- a new revision
update Purchasing.PurchaseOrderHeader set Status = 2 where PurchaseOrderID = 1     -- not a new revision

---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
select RevisionNumber, Status, Freight
from Purchasing.PurchaseOrderHeader
where PurchaseOrderID = 1

select 'rows' as assert

-- Expected: RevisionNumber was 0, one of the two updates is a new revision
select 1 as RevisionNumber, 2 as Status, cast(5 as money) as Freight
