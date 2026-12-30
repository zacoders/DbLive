---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- order 1, the only one of its territory: setup.test.sql

---------------------------------------------------------
-- Act
---------------------------------------------------------
update Sales.SalesOrderHeader set SubTotal = 100 where SalesOrderID = 1    -- a new revision, and SalesYTD of the territory
update Sales.SalesOrderHeader set Status = 5 where SalesOrderID = 1        -- not a new revision

---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
select h.RevisionNumber, t.SalesYTD
from Sales.SalesOrderHeader h
    join Sales.SalesTerritory t on t.TerritoryID = h.TerritoryID
where h.SalesOrderID = 1

select 'rows' as assert

-- Expected: RevisionNumber was 0, one of the two updates is a new revision. SalesYTD is SubTotal of the only order
select 1 as RevisionNumber, cast(100 as money) as SalesYTD
