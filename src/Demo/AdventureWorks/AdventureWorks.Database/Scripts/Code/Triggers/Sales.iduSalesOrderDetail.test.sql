---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- order 1, without lines, its customer, product 1 and special offer 1: setup.test.sql

---------------------------------------------------------
-- Act
---------------------------------------------------------
insert into Sales.SalesOrderDetail ( SalesOrderID, OrderQty, ProductID, SpecialOfferID, UnitPrice )
values ( 1, 2, 1, 1, 10 )

---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual

-- the order
select SubTotal, RevisionNumber
from Sales.SalesOrderHeader
where SalesOrderID = 1

-- the log of the products
select TransactionType, Quantity, ActualCost
from Production.TransactionHistory
where ReferenceOrderID = 1

-- the purchases of the customer
select Demographics.value('declare default element namespace "http://schemas.microsoft.com/sqlserver/2004/07/adventure-works/IndividualSurvey"; (/IndividualSurvey/TotalPurchaseYTD)[1]', 'money') as TotalPurchaseYTD
from Person.Person
where BusinessEntityID = 3

select 'rows' as assert

-- Expected

-- the order: SubTotal = 2 * 10. RevisionNumber was 0, and the new SubTotal is a new revision
select cast(20 as money) as SubTotal, 1 as RevisionNumber

-- the log of the products: ActualCost is the price of one
select 'S' as TransactionType, 2 as Quantity, cast(10 as money) as ActualCost

-- the purchases of the customer: TotalPurchaseYTD was 0, from the trigger Person.iuPerson
select cast(20 as money) as TotalPurchaseYTD
