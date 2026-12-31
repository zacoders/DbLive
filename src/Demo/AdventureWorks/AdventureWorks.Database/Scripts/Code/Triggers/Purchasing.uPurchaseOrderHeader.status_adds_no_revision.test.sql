---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- order 1, RevisionNumber is 0: setup.test.sql

---------------------------------------------------------
-- Act
---------------------------------------------------------
update Purchasing.PurchaseOrderHeader 
set Status = 2 
where PurchaseOrderID = 1    -- approved

---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
select RevisionNumber
from Purchasing.PurchaseOrderHeader
where PurchaseOrderID = 1

select 'rows' as assert

-- Expected
select 0 as RevisionNumber
