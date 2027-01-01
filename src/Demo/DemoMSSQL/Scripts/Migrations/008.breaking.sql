/* 
	Breaking Migration: 
		* Removing Name column from Users table
		* Dropping the temporary data migration trigger

	Runs in one transaction and locks dbo.Users, for reads too. Each statement changes only the metadata, 
	so the lock is short, whatever the size of the table.
*/

-- "with nocheck": new rows are checked, the existing ones are not read. With "with check" nobody can read or write
-- the table until all of its rows are checked, and "check constraint" later locks it in the same way.
-- That every name was copied is checked before the release, by the tests of 008.migration.sql.
-- On a small table use "with check": SQL Server does not trust this constraint (sys.check_constraints.is_not_trusted).
-- Not in 008.migration.sql: a row of the old application has no FullName until the trigger fills it, after the check.
alter table dbo.Users with nocheck
add constraint CK_Users_FullName_NotNull check ( FullName is not null )
go

drop trigger dbo.TMP_Users_SyncFullName
go

-- UX_Users_FullName keeps its filter: without the filter the index has to be built again, from the whole table.
-- A search by the name uses it as it is. Only a foreign key cannot refer to it.
drop index IDX_Users_Name on dbo.Users
go

alter table dbo.Users
drop constraint TMP_DF_Users_Name, column Name
go
