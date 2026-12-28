-- The rows of the trigger tests. Every ID is 1, but: business entity 1 is an employee, 2 a vendor, 3 a customer.
-- The orders have no lines: a test adds them, and the triggers fire in the test.

set identity_insert Person.BusinessEntity on
insert into Person.BusinessEntity ( BusinessEntityID ) values ( 1 ), ( 2 ), ( 3 )
set identity_insert Person.BusinessEntity off
go

insert into Person.Person ( BusinessEntityID, PersonType, FirstName, LastName )
values ( 1, 'EM', 'Ann', 'Smith' )
     , ( 3, 'IN', 'Bob', 'Brown' )

insert into HumanResources.Employee ( BusinessEntityID, NationalIDNumber, LoginID, JobTitle, BirthDate, MaritalStatus, Gender, HireDate )
values ( 1, '100', 'adventure-works\ann', 'Buyer', '1980-01-01', 'S', 'F', '2020-01-01' )

insert into Purchasing.Vendor ( BusinessEntityID, AccountNumber, Name, CreditRating )
values ( 2, 'VENDOR0001', 'Vendor', 1 )
go

set identity_insert Production.Product on
insert into Production.Product ( ProductID, Name, ProductNumber, SafetyStockLevel, ReorderPoint, StandardCost, ListPrice, DaysToManufacture, SellStartDate )
values ( 1, 'Bike', 'BK-1', 100, 50, 5, 10, 1, '2003-01-01' )
set identity_insert Production.Product off

set identity_insert Purchasing.ShipMethod on
insert into Purchasing.ShipMethod ( ShipMethodID, Name, ShipBase, ShipRate ) values ( 1, 'Truck', 1, 1 )
set identity_insert Purchasing.ShipMethod off
go

set identity_insert Purchasing.PurchaseOrderHeader on
insert into Purchasing.PurchaseOrderHeader ( PurchaseOrderID, EmployeeID, VendorID, ShipMethodID ) values ( 1, 1, 2, 1 )
set identity_insert Purchasing.PurchaseOrderHeader off
go

insert into Person.CountryRegion ( CountryRegionCode, Name ) values ( 'US', 'United States' )

set identity_insert Sales.SalesTerritory on
insert into Sales.SalesTerritory ( TerritoryID, Name, CountryRegionCode, [Group] ) values ( 1, 'Northwest', 'US', 'North America' )
set identity_insert Sales.SalesTerritory off

set identity_insert Person.StateProvince on
insert into Person.StateProvince ( StateProvinceID, StateProvinceCode, CountryRegionCode, Name, TerritoryID ) values ( 1, 'WA', 'US', 'Washington', 1 )
set identity_insert Person.StateProvince off

set identity_insert Person.Address on
insert into Person.Address ( AddressID, AddressLine1, City, StateProvinceID, PostalCode ) values ( 1, '1 Main Street', 'Seattle', 1, '98101' )
set identity_insert Person.Address off

set identity_insert Sales.Customer on
insert into Sales.Customer ( CustomerID, PersonID, TerritoryID ) values ( 1, 3, 1 )
set identity_insert Sales.Customer off

set identity_insert Sales.SpecialOffer on
insert into Sales.SpecialOffer ( SpecialOfferID, Description, Type, Category, StartDate, EndDate ) values ( 1, 'No discount', 'No discount', 'No discount', '2003-01-01', '2030-01-01' )
set identity_insert Sales.SpecialOffer off

insert into Sales.SpecialOfferProduct ( SpecialOfferID, ProductID ) values ( 1, 1 )
go

-- A shipped order (status 5) of the accounting year (dbo.ufnGetAccountingStartDate): it counts in SalesYTD of the territory.
set identity_insert Sales.SalesOrderHeader on
insert into Sales.SalesOrderHeader ( SalesOrderID, OrderDate, DueDate, Status, CustomerID, TerritoryID, BillToAddressID, ShipToAddressID, ShipMethodID )
values ( 1, '2004-01-15', '2004-01-20', 5, 1, 1, 1, 1, 1 )
set identity_insert Sales.SalesOrderHeader off
go
