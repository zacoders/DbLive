# AdventureWorks on DbLive

The schema of [AdventureWorks](https://github.com/microsoft/sql-server-samples/tree/master/samples/databases/adventure-works), the sample database of Microsoft, as a DbLive project: 71 tables with their views, functions, procedures and triggers. It has no data; the tests insert the rows they need.

It shows what DbLive does with a larger, older schema:

- folder ordering of the code (`CodeSubFoldersDeploymentOrder` in `settings.json`);
- SQL tests next to the code, with shared rows in `setup.test.sql`;
- how to retire old objects: breaking scripts drop two procedures and a table;
- AfterDeploy scripts that set descriptions and turn on Query Store on every deployment.

Run the tests (Docker must be running):

```bash
dotnet test src/Demo/AdventureWorks/AdventureWorks.Tests --filter "Category!=LocalOnly"
```

## This is not a copy of the original

People copy code from demo projects, and so do AI agents. The original comes from the time of SQL Server 2005, and some of its code is a bad example today. We do not want to teach it. We changed the worst part, the handling of errors, and list below [what is left and should not be copied](#do-not-copy-this).

### Errors reach the caller

In the original, 3 procedures and 8 triggers catch every error, write it to the table `dbo.ErrorLog` and do not raise it again:

```sql
-- the original
BEGIN TRY
    UPDATE [HumanResources].[Employee] SET ...
END TRY
BEGIN CATCH
    EXECUTE [dbo].[uspLogError];
END CATCH;
```

What is wrong with it:

- **The caller does not learn about the error.** A procedure ends as if it had succeeded, and the application believes that the data is saved. A trigger rolls back, and the application gets only `The transaction ended in the trigger. The batch has been aborted.`
- **It hides bugs.** The trigger `Production.uWorkOrder` never filled a required column, so every change of the quantity of a work order failed, and nothing told the application why.
- **A log does not belong in the database.** The application writes the log: it knows the user and the request, and it has the tools for it.

Here nothing catches the error, so there is less code, and the caller gets the error of the server:

```sql
-- here
UPDATE [HumanResources].[Employee] SET ...
```

A procedure with a transaction of its own starts with `SET XACT_ABORT ON`: an error then rolls back the whole transaction. In a trigger it is on by default.

### All changes

| Object | Change |
|--------|--------|
| `HumanResources.uspUpdateEmployeeLogin`, `uspUpdateEmployeePersonalInfo` | No `CATCH` block |
| `HumanResources.uspUpdateEmployeeHireInfo` | No `CATCH` block, `SET XACT_ABORT ON` |
| Triggers on work orders, purchase orders and sales orders | No `CATCH` block |
| `Production.uWorkOrder` | Also fills `ActualCost`, the bug above |
| `Purchasing.uPurchaseOrderDetail` | Also writes one row of history for a changed line. The original writes it once for every line of the order |
| `Purchasing.dVendor`, `HumanResources.dEmployee` | `THROW` instead of `RAISERROR` with severity 10, which is a message and not an error |
| `dbo.uspLogError`, `dbo.uspPrintError`, `dbo.ErrorLog` | Dropped by breaking scripts, because nothing uses them any more. `002.ErrorLog.sql` still creates the table: an applied migration is not edited |
| `Person.vStateProvinceCountryRegion`, `Production.vProductAndDescription` | In a migration, not in `Code`: they are [indexed views](../../../docs/deployment/code.md#indexed-views), which store rows |
| `dbo.uspSearchCandidateResumes` | Commented out: it needs full-text search |
| All files in `Code` | `CREATE OR ALTER`, so that DbLive can run a file again |

The tests named `*.error_reaches_the_caller.test.sql` and `*.rejects_*.test.sql` check that the errors arrive.

## Do not copy this

The rest of the code is as Microsoft wrote it. We keep it, because with a new design it would be another database. Take this project as an example of how to organize the scripts of a database, not of how to design one or write SQL. In particular, do not copy:

| In this project | Why it is bad | Do this instead |
|-----------------|---------------|-----------------|
| **Business logic in triggers.** An `INSERT` of one row into `Sales.SalesOrderDetail` changes up to five more tables: the transaction history, the order, the customer, the sales person and the territory | Nobody who reads the `INSERT` sees it. It is hard to debug, and it makes every change of an order slower | A procedure that does all the steps, one after another |
| **Totals kept by triggers.** After a `DELETE` of an order line, `SubTotal` of the order still includes it. An `INSERT` of two lines adds only one of them to `TotalPurchaseYTD` of the customer | A trigger has to be right for every statement and any number of rows. This one is not, and there is no error | Compute the total in a query, or set it in the procedure that changes the lines |
| **Hard-coded dates.** `dbo.ufnGetAccountingStartDate` and `dbo.ufnGetAccountingEndDate` always return the year from July 2003 to June 2004, and the view `Sales.vSalesPersonSalesByFiscalYears` has columns for 2002 to 2004 | The code is wrong as soon as the year is over, and there is no error: `SalesYTD` does not change for an order of today | Take the period as a parameter, compute it from the current date, or keep it in a table |
| **Scalar functions with a query inside**, for example `dbo.ufnGetStock` and `dbo.ufnGetProductListPrice` | In a query over many rows the function can run its own query for every row | A join, or an inline table-valued function |
| **`tinyint` for a counter that grows.** A trigger adds 1 to `RevisionNumber` of an order on every change except a change of the status | The largest value is 255. The next change of the order fails with an overflow error | `int` |

For new code look at [DemoMSSQL](../DemoMSSQL), for example [SaveOrder.sql](../DemoMSSQL/Scripts/Code/sales/SaveOrder.sql).

## License

The original is © Microsoft Corporation, under the [MIT License](https://github.com/microsoft/sql-server-samples/blob/master/license.txt).
