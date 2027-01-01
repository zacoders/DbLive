-- Nothing writes to the table any more: dbo.uspLogError is dropped by Code/StoredProcedures/uspLogError.breaking.sql,
-- which runs before the breaking scripts of the migrations.

drop table if exists dbo.ErrorLog
go
