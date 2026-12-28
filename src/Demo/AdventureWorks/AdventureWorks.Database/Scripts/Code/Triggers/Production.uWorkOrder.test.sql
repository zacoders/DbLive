-- Arrange
insert into Production.WorkOrder ( ProductID, OrderQty, ScrappedQty, StartDate, DueDate )
values ( 1, 5, 0, '2004-01-15', '2004-01-20' )

-- Act
update Production.WorkOrder set OrderQty = 7

select ProductID, TransactionType, Quantity, ActualCost
from Production.TransactionHistory
order by TransactionID

-- Assert
select 'rows' as assert

select *
from ( values ( 1, 'W', 5, cast(0 as money) )      -- the insert
            , ( 1, 'W', 7, cast(0 as money) )      -- the update
) t ( ProductID, TransactionType, Quantity, ActualCost )
