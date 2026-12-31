/* 
	dbo.Users.Name becomes FullName
	* new column dbo.Users.FullName
	* and a data migration trigger, which keeps both columns equal
	* data migration to the new column

	No step blocks dbo.Users for long, whatever its size: a step changes only the metadata, or builds the index online,
	or locks one batch of rows.

	Runs without a transaction (008.migration.settings.json): in one transaction, alter table would lock dbo.Users,
	for reads too, until all names are copied. After a failure the next deployment runs the whole script again,
	so each step can run twice.
*/

if col_length('dbo.Users', 'FullName') is null

	alter table dbo.Users add
		FullName nvarchar(128) null
		-- Temporary: the new application inserts rows without Name. Its "not null" and its unique index are checked before
		-- the trigger below replaces the value, so the default is another one in every row.
	  , constraint TMP_DF_Users_Name default newid() for Name
go

-- The filter: when the old application inserts rows, FullName is null until the trigger fills it,
-- and a unique index without the filter allows only one null.
-- Before the copy: the column is still empty, so the build only reads the table.
if not exists ( select *
				from sys.indexes
				where object_id = object_id('dbo.Users')
				  and name = 'UX_Users_FullName' )

	create unique index UX_Users_FullName 
	on dbo.Users ( FullName ) 
	where FullName is not null
	with ( online = on ) -- Enterprise, Developer, Azure SQL. Without it nobody can write dbo.Users until the index is built
go

-- Temporary: keeps both columns equal while the old and the new application run
create or alter trigger dbo.TMP_Users_SyncFullName
on dbo.Users
after insert, update
as
	set nocount on;

	-- the updates below fire the trigger again in a database with RECURSIVE_TRIGGERS on: stop at the second call
	if trigger_nestlevel(@@procid) > 1 return;

	-- update() and not a comparison of the values: a change of case only is a change too
	if update(FullName) -- true for every insert, also of the old application
	begin
		-- the new application wrote FullName
		update u
		set Name = i.FullName
		from dbo.Users u
			join Inserted i on i.UserId = u.UserId
		where i.FullName is not null
		   or exists ( select * from Deleted ); -- an update to null fails, as Name is not null

		-- the old application inserted a row without FullName
		update u
		set FullName = i.Name
		from dbo.Users u
			join Inserted i on i.UserId = u.UserId
		where i.FullName is null
		  and not exists ( select * from Deleted );
	end
	else if update(Name) -- the old application changed Name
	begin
		update u
		set FullName = i.Name
		from dbo.Users u
			join Inserted i on i.UserId = u.UserId;
	end
go

-- Initial data migration: copies the existing names, 1000 users per batch.
-- No transaction: each batch commits on its own and locks only its rows.
-- Starts from the smallest id, not from 0: ids can be 0 or negative.
declare @FromId int = ( select min(UserId) from dbo.Users )
	  , @ToId int
	  , @RowCount int
	  , @BatchSize int = 1000; -- keep it small, so that the locks do not escalate to the whole table

while 1 = 1
begin
	-- the last user of the batch
	select @ToId = max(UserId), @RowCount = count(*)
	from ( select top ( @BatchSize ) UserId
		   from dbo.Users
		   where UserId >= @FromId
		   order by UserId
		 ) b;

	-- A no-op update: it changes no name, but fires the trigger, which writes FullName.
	-- Not "set FullName = Name": the trigger would write Name again, and with the index on Name
	-- the copy and the updates of the running application deadlock.
	update dbo.Users
	set Name = Name
	where UserId >= @FromId
	  and UserId <= @ToId
	  and FullName is null; -- the other rows are copied already, by the trigger or by an earlier run of the script

	if @RowCount < @BatchSize break;

	-- this user is done, the next batch only starts from it
	set @FromId = @ToId;
end
go
