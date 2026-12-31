---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- order 1, RevisionNumber is 0: setup.test.sql

---------------------------------------------------------
-- Act
---------------------------------------------------------
update Sales.SalesOrderHeader 
set Status = 6 
where SalesOrderID = 1    -- cancelled, it was shipped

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
