---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- product 1: setup.test.sql

-- the work order to change
insert into Production.WorkOrder ( ProductID, OrderQty, ScrappedQty, StartDate, DueDate )
values ( 1, 5, 0, '2004-01-15', '2004-01-20' )

-- Act
update Production.WorkOrder set OrderQty = 7

---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
select ProductID, TransactionType, Quantity, ActualCost
from Production.TransactionHistory
order by TransactionID

select 'rows' as assert

-- Expected
select *
from ( values ( 1, 'W', 5, cast(0 as money) )      -- the insert of the arrange
            , ( 1, 'W', 7, cast(0 as money) )      -- the update
) t ( ProductID, TransactionType, Quantity, ActualCost )
