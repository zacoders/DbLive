-- Act
insert into Sales.SalesOrderDetail ( SalesOrderID, OrderQty, ProductID, SpecialOfferID, UnitPrice )
values ( 1, 2, 1, 1, 10 )

select h.SubTotal, h.RevisionNumber, t.TransactionType, t.Quantity, t.ActualCost
     , p.Demographics.value('declare default element namespace "http://schemas.microsoft.com/sqlserver/2004/07/adventure-works/IndividualSurvey"; (/IndividualSurvey/TotalPurchaseYTD)[1]', 'money') as TotalPurchaseYTD
from Sales.SalesOrderHeader h
    join Production.TransactionHistory t on t.ReferenceOrderID = h.SalesOrderID
    join Sales.Customer c on c.CustomerID = h.CustomerID
    join Person.Person p on p.BusinessEntityID = c.PersonID
order by t.TransactionID

-- Assert
select 'rows' as assert

select cast(20 as money) as SubTotal, 1 as RevisionNumber, 'S' as TransactionType, 2 as Quantity, cast(10 as money) as ActualCost, cast(20 as money) as TotalPurchaseYTD
