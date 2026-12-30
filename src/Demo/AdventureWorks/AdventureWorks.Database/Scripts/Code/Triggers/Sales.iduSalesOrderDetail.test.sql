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

-- Actual: the order, the log of the products and the purchases of the customer
select h.SubTotal, h.RevisionNumber, t.TransactionType, t.Quantity, t.ActualCost
     , p.Demographics.value('declare default element namespace "http://schemas.microsoft.com/sqlserver/2004/07/adventure-works/IndividualSurvey"; (/IndividualSurvey/TotalPurchaseYTD)[1]', 'money') as TotalPurchaseYTD
from Sales.SalesOrderHeader h
    join Production.TransactionHistory t on t.ReferenceOrderID = h.SalesOrderID
    join Sales.Customer c on c.CustomerID = h.CustomerID
    join Person.Person p on p.BusinessEntityID = c.PersonID
order by t.TransactionID

select 'rows' as assert

-- Expected: SubTotal = 2 * 10. RevisionNumber was 0, and the new SubTotal is a new revision. ActualCost is the price of one.
-- TotalPurchaseYTD was 0, from the trigger Person.iuPerson
select cast(20 as money) as SubTotal, 1 as RevisionNumber, 'S' as TransactionType, 2 as Quantity, cast(10 as money) as ActualCost, cast(20 as money) as TotalPurchaseYTD
