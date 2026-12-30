-- Arrange
-- order 1, product 1 and special offer 1: setup.test.sql

-- RevisionNumber is a tinyint: the next change of the order fails in the trigger that adds 1 to it.
-- With Status in the same update that trigger does nothing.
update Sales.SalesOrderHeader set RevisionNumber = 255, Status = 5 where SalesOrderID = 1

-- Expect
select 'error' as expect, 'Arithmetic overflow error for data type tinyint, value = 256.' as message

-- Act
-- the trigger of the line writes SubTotal of the order, and that fires the trigger of the order
insert into Sales.SalesOrderDetail ( SalesOrderID, OrderQty, ProductID, SpecialOfferID, UnitPrice )
values ( 1, 2, 1, 1, 10 )
