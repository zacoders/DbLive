-- Arrange
-- order 1: setup.test.sql

-- RevisionNumber is a tinyint: the next change of the order fails in the trigger that adds 1 to it.
-- With Status in the same update that trigger does nothing.
update Purchasing.PurchaseOrderHeader set RevisionNumber = 255, Status = 2 where PurchaseOrderID = 1

-- Expect
select 'error' as expect, 'Arithmetic overflow error for data type tinyint, value = 256.' as message

-- Act
update Purchasing.PurchaseOrderHeader set Freight = 5 where PurchaseOrderID = 1
