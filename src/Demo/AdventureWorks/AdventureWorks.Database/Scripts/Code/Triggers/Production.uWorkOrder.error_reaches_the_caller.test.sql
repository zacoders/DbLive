---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- product 1: setup.test.sql

-- the work order to change: its quantity is one that the constraint below allows
insert into Production.WorkOrder ( ProductID, OrderQty, ScrappedQty, StartDate, DueDate )
values ( 1, 5, 0, '2004-01-15', '2004-01-20' )

-- No value of a work order makes the insert of the trigger fail, so the test adds a constraint. It is rolled back with the test.
alter table Production.TransactionHistory add constraint CK_Test_Quantity check ( Quantity < 1000 )

---------------------------------------------------------
-- Expect
---------------------------------------------------------
select 'error' as expect, 'CK_Test_Quantity' as message

---------------------------------------------------------
-- Act
---------------------------------------------------------
update Production.WorkOrder set OrderQty = 1000
