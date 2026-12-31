---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- order 1, RevisionNumber is 0: setup.test.sql

---------------------------------------------------------
-- Act
---------------------------------------------------------
update Sales.SalesOrderHeader 
set Status = 6    -- cancelled, it was shipped
where SalesOrderID = 1

---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
select RevisionNumber
from Sales.SalesOrderHeader
where SalesOrderID = 1

select 'rows' as assert

-- Expected
select 0 as RevisionNumber
