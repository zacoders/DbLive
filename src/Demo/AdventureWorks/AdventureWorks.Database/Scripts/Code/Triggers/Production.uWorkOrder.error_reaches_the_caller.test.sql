-- Arrange
insert into Production.WorkOrder ( ProductID, OrderQty, ScrappedQty, StartDate, DueDate )
values ( 1, 5, 0, '2004-01-15', '2004-01-20' )

alter table Production.TransactionHistory add constraint CK_Test_Quantity check ( Quantity < 1000 )

-- Expect
select 'error' as expect, 'CK_Test_Quantity' as message

-- Act
update Production.WorkOrder set OrderQty = 1000
