-- Procedures and triggers called dbo.uspLogError in their CATCH blocks. Now their errors reach the caller,
-- and the application writes the log. The script runs on every breaking deployment, so it must be idempotent.

drop proc if exists dbo.uspLogError
go
