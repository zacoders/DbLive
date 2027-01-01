-- Arrange
-- product 1: setup.test.sql

-- No value of a work order makes the insert of the trigger fail, so the test adds a constraint. It is rolled back with the test.
alter table Production.TransactionHistory add constraint CK_Test_Quantity check ( Quantity < 1000 )

-- Expect
select 'error' as expect, 'CK_Test_Quantity' as message

-- Act
insert into Production.WorkOrder ( ProductID, OrderQty, ScrappedQty, StartDate, DueDate )
values ( 1, 1000, 0, '2004-01-15', '2004-01-20' )
