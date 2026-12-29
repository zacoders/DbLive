/* 
	Breaking Migration: 
		* Removing PhoneNumber column from Person table
		* Dropping temporary data migration triggers
	
*/

-- The trigger of the new table first: a write of the new application locks dbo.PersonPhones and then, in this
-- trigger, dbo.Person. Dropped in the other order, the two can deadlock, and the application gets Msg 1205.
drop trigger if exists dbo.TMP_DataMigration_PersonPhones_To_Person
go

drop trigger if exists dbo.TMP_DataMigration_Person_To_PersonPhones
go

alter table dbo.Person
drop column if exists PhoneNumber
go

