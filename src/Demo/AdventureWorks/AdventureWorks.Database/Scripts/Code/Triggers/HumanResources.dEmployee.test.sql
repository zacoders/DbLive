-- Expect
select 'error' as expect, 'Employees cannot be deleted.' as message, 50002 as code

-- Act
delete from HumanResources.Employee where BusinessEntityID = 1
