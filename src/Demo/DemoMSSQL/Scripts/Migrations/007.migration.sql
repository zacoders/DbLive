/* 
	* new table dbo.PersonPhones
	* and data migration triggers, one in each direction
	* data migration to a new table 

	Runs without a transaction (007.migration.settings.json): in one transaction, create trigger would lock
	dbo.Person, for reads too, until all phones are copied. After a failure the next deployment runs the whole
	script again, so each step can run twice.
*/

if object_id('dbo.PersonPhones') is null

	create table dbo.PersonPhones
	(
		PersonPhoneId int identity not null
	  , PersonId int not null
	  , PhoneNumber varchar(32) not null
	  , IsPrimary bit not null constraint DEF_PersonPhones_IsPrimary default 0
	  , CreatedUtc datetime2(2) not null
	  , ModifiedUtc datetime2(2) not null
	  , constraint PK_PersonPhones primary key clustered ( PersonPhoneId )

	  -- The old application deletes a person and does not know this table. Without the key the phones stay for good,
	  -- without the cascade the delete fails (Msg 547).
	  , constraint FK_PersonPhones_Person
			foreign key ( PersonId )
			references dbo.Person ( PersonId )
			on delete cascade
	)
go

-- The new application finds the phones of a person by PersonId
if not exists ( select *
				from sys.indexes
				where object_id = object_id('dbo.PersonPhones')
				  and name = 'IX_PersonPhones_PersonId' )

	create index IX_PersonPhones_PersonId 
	on dbo.PersonPhones ( PersonId )
go

-- One primary phone per person: dbo.Person.PhoneNumber has room for one.
-- To switch it, update both rows in one statement, or clear the old one first.
if not exists ( select *
				from sys.indexes
				where object_id = object_id('dbo.PersonPhones')
				  and name = 'UX_PersonPhones_Primary' )

	create unique index UX_PersonPhones_Primary 
	on dbo.PersonPhones ( PersonId ) 
	where IsPrimary = 1
go

-- Temporary: what the old application writes goes to the new table
create or alter trigger dbo.TMP_DataMigration_Person_To_PersonPhones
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
		-- forceseek: without it SQL Server scans the table in a part of the batches below, and locks all of it
		select pp.*
		from dbo.PersonPhones pp with ( forceseek )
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
create or alter trigger dbo.TMP_DataMigration_PersonPhones_To_Person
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

-- Initial data migration: copies the existing phones, 1000 persons per batch.
-- No transaction: each batch commits on its own and locks only its rows of dbo.Person.
-- Starts from the smallest id, not from 0: ids can be 0 or negative.
declare @FromId int = ( select min(PersonId) from dbo.Person )
	  , @ToId int
	  , @RowCount int
	  , @BatchSize int = 1000; -- keep it small, so that the locks do not escalate to the whole table

while 1 = 1
begin
	-- the last person of the batch
	select @ToId = max(PersonId), @RowCount = count(*)
	from ( select top ( @BatchSize ) PersonId
		   from dbo.Person
		   where PersonId >= @FromId
		   order by PersonId
		 ) b;

	-- A no-op update: it changes no data, but fires the trigger of dbo.Person,
	-- which copies the phones of the batch to dbo.PersonPhones.
	-- It has to set PhoneNumber, the trigger ignores an update of other columns.
	update dbo.Person
	set PhoneNumber = PhoneNumber
	where PersonId >= @FromId
	  and PersonId <= @ToId;

	if @RowCount < @BatchSize break;

	-- this person is done, the next batch only starts from it
	set @FromId = @ToId;
end
go