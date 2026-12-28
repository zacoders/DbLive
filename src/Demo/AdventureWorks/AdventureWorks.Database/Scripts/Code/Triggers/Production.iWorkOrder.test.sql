-- Act
insert into Production.WorkOrder ( ProductID, OrderQty, ScrappedQty, StartDate, DueDate )
values ( 1, 5, 0, '2004-01-15', '2004-01-20' )

select ProductID, TransactionType, Quantity, ActualCost
from Production.TransactionHistory
order by TransactionID

-- Assert
select 'rows' as assert

select 1 as ProductID, 'W' as TransactionType, 5 as Quantity, cast(0 as money) as ActualCost
