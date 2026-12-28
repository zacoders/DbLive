-- This version only drops dbo.ErrorLog, in 012.breaking.sql: until the breaking deployment
-- the previous release can still write to it. A breaking script needs a migration of its version.

select 1
go
