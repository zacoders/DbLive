-- sales.SaveOrder replaced sales.AddOrder.
-- The old procedure is dropped in the breaking phase, after the applications that call it are gone.
-- The script runs on every breaking deployment, so it must be idempotent.

drop proc if exists sales.AddOrder
go
