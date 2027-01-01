-- Arrange
-- vendor 2: setup.test.sql

-- Expect
select 'error' as expect, 'Vendors cannot be deleted.' as message, 50001 as code

-- Act
delete from Purchasing.Vendor where BusinessEntityID = 2
