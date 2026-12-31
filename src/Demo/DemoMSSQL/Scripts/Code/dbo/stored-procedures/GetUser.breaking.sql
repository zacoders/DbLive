-- GetUser.sql creates dbo.GetUser3. It created dbo.GetUser and then dbo.GetUser2, until their contracts changed.
-- The old versions are dropped in the breaking phase, after the applications that call them are gone.
-- The script runs on every breaking deployment, so it must be idempotent.

drop proc if exists dbo.GetUser
go

drop proc if exists dbo.GetUser2
go
