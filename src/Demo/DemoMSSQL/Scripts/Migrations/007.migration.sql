/* 
	* new table dbo.PersonPhones
	* and data migration triggers, one in each direction
	* data migration to a new table 
*/

create table dbo.PersonPhones
(
	PersonPhoneId int identity not null
  , PersonId int not null
  , PhoneNumber varchar(32) not null
  , IsPrimary bit not null constraint DEF_PersonPhones_IsPrimary default 0
  , CreatedUtc datetime2(2) not null
  , ModifiedUtc datetime2(2) not null
  , constraint PK_PersonPhones primary key clustered ( PersonPhoneId )
)
go

-- One primary phone per person: dbo.Person.PhoneNumber has room for one.
-- To switch it, update both rows in one statement, or clear the old one first.
create unique index UX_PersonPhones_Primary on dbo.PersonPhones ( PersonId ) where IsPrimary = 1
go

-- Temporary: what the old application writes goes to the new table
create trigger dbo.TMP_DataMigration_Person_To_PersonPhones
on dbo.Person
after insert, update
as
	set nocount on;

	-- the two triggers fire each other: stop at the second call
	if trigger_nestlevel(@@procid) > 1 return;

	-- an update of another column does not touch the phones
	if not update(PhoneNumber) return;

	-- only the primary phone is synced: Person.PhoneNumber knows nothing about
	-- other phones, they are added by the new application and must not be touched.
	with cteSource
	as (
		select *
		from Inserted
		where PhoneNumber is not null
	),
	cteTarget
	as (
		select pp.*
		from dbo.PersonPhones pp
		where pp.IsPrimary = 1
		  and pp.PersonId in ( select PersonId from Inserted )
	)
	merge into cteTarget as t
	using cteSource s on s.PersonId = t.PersonId
	when matched then
		update set
			PhoneNumber = s.PhoneNumber
		  , ModifiedUtc = sysutcdatetime()
	when not matched then
		insert ( PersonId, PhoneNumber, IsPrimary, CreatedUtc, ModifiedUtc )
		values ( s.PersonId, s.PhoneNumber, 1, sysutcdatetime(), sysutcdatetime() )
	when not matched by source then
		-- the phone number was removed from dbo.Person
		delete;
go

-- Temporary: what the new application writes goes back to the old column.
-- The old application reads it, also after a rollback of the new one.
create trigger dbo.TMP_DataMigration_PersonPhones_To_Person
on dbo.PersonPhones
after insert, update, delete
as
	set nocount on;

	-- the two triggers fire each other: stop at the second call
	if trigger_nestlevel(@@procid) > 1 return;

	-- PhoneNumber gets null when the person has no primary phone any more
	update p
	set PhoneNumber = pp.PhoneNumber
	from dbo.Person p
		left join dbo.PersonPhones pp on pp.PersonId = p.PersonId and pp.IsPrimary = 1
	where p.PersonId in
	(
		select PersonId from Inserted where IsPrimary = 1
		union
		select PersonId from Deleted where IsPrimary = 1
	);
go

-- initial data migration: a no-op update that fires the trigger of dbo.Person.
-- It has to set PhoneNumber, the trigger ignores an update of other columns.
update dbo.Person
set PhoneNumber = PhoneNumber
go