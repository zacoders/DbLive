---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- order 1, shipped, the only one of territory 1: setup.test.sql

---------------------------------------------------------
-- Act
---------------------------------------------------------
update Sales.SalesOrderHeader 
set SubTotal = 100 
where SalesOrderID = 1

---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
select SalesYTD
from Sales.SalesTerritory
where TerritoryID = 1

select 'rows' as assert

-- Expected: SubTotal of the only order
select cast(100 as money) as SalesYTD
