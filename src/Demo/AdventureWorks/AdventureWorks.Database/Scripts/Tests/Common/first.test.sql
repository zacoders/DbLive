-- The DDL trigger ddlDatabaseTriggerLog logs every change of the schema.

-- Act
-- the deployment of the project, after Migrations/001.DatabaseLog.sql has created the trigger

-- Assert
select *
from dbo.DatabaseLog

select assert = 'has-rows'
