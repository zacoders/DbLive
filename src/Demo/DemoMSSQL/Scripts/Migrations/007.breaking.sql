/* 
	Breaking Migration: 
		* Removing PhoneNumber column from Person table
		* Dropping temporary data migration triggers
	
*/

drop trigger if exists dbo.TMP_DataMigration_Person_To_PersonPhones
go

drop trigger if exists dbo.TMP_DataMigration_PersonPhones_To_Person
go

alter table dbo.Person
drop column if exists PhoneNumber
go

