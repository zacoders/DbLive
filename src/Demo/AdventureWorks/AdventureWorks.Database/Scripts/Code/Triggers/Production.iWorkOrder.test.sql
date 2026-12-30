---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- product 1: setup.test.sql

---------------------------------------------------------
-- Act
---------------------------------------------------------
insert into Production.WorkOrder ( ProductID, OrderQty, ScrappedQty, StartDate, DueDate )
values ( 1, 5, 0, '2004-01-15', '2004-01-20' )

---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
select ProductID, TransactionType, Quantity, ActualCost
from Production.TransactionHistory
order by TransactionID

select 'rows' as assert

-- Expected: W is a work order, and the trigger writes 0 as its cost
select 1 as ProductID, 'W' as TransactionType, 5 as Quantity, cast(0 as money) as ActualCost
