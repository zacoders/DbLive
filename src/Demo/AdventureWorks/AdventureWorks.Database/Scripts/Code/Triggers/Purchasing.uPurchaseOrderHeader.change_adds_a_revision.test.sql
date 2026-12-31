---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- order 1, RevisionNumber is 0: setup.test.sql

---------------------------------------------------------
-- Act
---------------------------------------------------------
update Purchasing.PurchaseOrderHeader 
set Freight = 5 
where PurchaseOrderID = 1

---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
select RevisionNumber
from Purchasing.PurchaseOrderHeader
where PurchaseOrderID = 1

select 'rows' as assert

-- Expected
select 1 as RevisionNumber
