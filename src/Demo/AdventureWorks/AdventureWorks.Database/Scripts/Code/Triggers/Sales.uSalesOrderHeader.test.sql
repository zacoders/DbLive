-- Act
update Sales.SalesOrderHeader set SubTotal = 100 where SalesOrderID = 1    -- a new revision, and SalesYTD of the territory
update Sales.SalesOrderHeader set Status = 5 where SalesOrderID = 1        -- not a new revision

select h.RevisionNumber, t.SalesYTD
from Sales.SalesOrderHeader h
    join Sales.SalesTerritory t on t.TerritoryID = h.TerritoryID
where h.SalesOrderID = 1

-- Assert
select 'rows' as assert

select 1 as RevisionNumber, cast(100 as money) as SalesYTD
