---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- order 1, RevisionNumber is 0: setup.test.sql

---------------------------------------------------------
-- Act
---------------------------------------------------------
update Sales.SalesOrderHeader 
set Freight = 5 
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
select 1 as RevisionNumber
