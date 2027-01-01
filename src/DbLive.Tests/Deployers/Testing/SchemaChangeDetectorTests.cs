namespace DbLive.Tests.Deployers.Testing;

public class SchemaChangeDetectorTests
{
	[Theory]
	[InlineData("create or alter procedure dbo.SendEmail as select 1;")]
	[InlineData("CREATE OR REPLACE FUNCTION f() returns int language sql as $$ select 1 $$;")]
	[InlineData("alter table dbo.Orders nocheck constraint all;")]
	[InlineData("alter\n\ttable orders drop constraint fk;")]
	[InlineData("create table dbo.EmailLog ( Id int );")]
	[InlineData("drop view if exists dbo.V;")]
	[InlineData("truncate table dbo.Orders;")]
	[InlineData("disable trigger dbo.Trg on dbo.Orders;")]
	[InlineData("exec sp_rename 'dbo.Orders', 'Orders2';")]
	[InlineData("exec sys.sp_refreshsqlmodule @FullName;")]
	// a test file is one batch on SQL Server, so a test without a setup replaces a procedure this way.
	[InlineData("exec('create or alter procedure dbo.P as select 1');")]
	// '--' in a string does not begin a comment, and a quote in a comment does not begin a string.
	[InlineData("select '--'; drop table dbo.T;")]
	[InlineData("-- it's a test\ndrop table dbo.T; -- it's gone")]
	[InlineData("select 'it''s /*'; drop table dbo.T; select '*/';")]
	// an apostrophe in other quotes than '...'.
	[InlineData("select 1 as [it's]; select '--'; drop table dbo.T;")]
	[InlineData("select 1 as \"it's\"; select '--'; drop table dbo.T;")]
	[InlineData(@"select E'it\'s -- x'; create or replace function f() returns int language sql as 'select 1';")]
	[InlineData("select $$it's$$; select '--'; drop table t;")]
	[InlineData("select $a$it's$a$; select '--'; drop table t;")]
	[InlineData("/* a /* b */ it's */ select '--'; drop table t;")]
	[InlineData("select array['a]', 'b --']; drop table t;")]
	// '--' and '/*' in quotes.
	[InlineData("select 1 as [--]; drop table dbo.T;")]
	[InlineData("select 1 as \"/*\"; drop table dbo.T; select 1 as \"*/\";")]
	[InlineData("select $$ -- $$; drop table t;")]
	[InlineData("select '\n-- x\n'; drop table t;")]
	// '--' in a comment, '/*' in a comment to the end of the line, '/*' made of the ends of two comments.
	[InlineData("/* a\n-- b */ drop table t;")]
	[InlineData("-- it's /*\ndrop table t; /* x */")]
	[InlineData("/* a /* it's */*/ drop table t; -- */")]
	// a comment with a quote is not removed: the text alone does not show that it is a comment.
	[InlineData("-- the customer's order: create it\nselect 1;")]
	[InlineData("/* drop table [dbo].[T] */ select 1;")]
	// visible to every session.
	[InlineData("create table ##shared ( Id int );")]
	// a temporary table next to a real one.
	[InlineData("create table #t ( Id int ); create table dbo.T ( Id int );")]
	public void Changes_objects(string sql) => Assert.True(SchemaChangeDetector.ChangesObjects(sql));

	[Theory]
	[InlineData("")]
	[InlineData("insert into dbo.Orders values ( 1 ); exec dbo.CreateOrder; select 'rows' as assert; select 1 as x;")]
	[InlineData("exec dbo.create_order; select created, dropped from dbo.Orders;")]
	[InlineData("-- Arrange: create an order\ninsert into dbo.Orders values ( 1 );")]
	[InlineData("/* drop table dbo.T;\n   alter table dbo.T */ select 1;")]
	[InlineData("select 1; -- create an order\r\nselect 2; -- drop it")]
	[InlineData("/* a /* drop table dbo.T */ b */ select 1;")]
	[InlineData("do $$ begin\n  -- create an order\n  perform add_order(); /* drop it */\nend $$;")]
	[InlineData("create table #t ( Id int ); truncate table #t; drop table #t;")]
	[InlineData("drop table if exists #t; create table [#t] ( Id int );")]
	[InlineData("drop table if exists tempdb..#t;")]
	[InlineData("create temp table t ( id int );")]
	[InlineData("create temporary table t as select 1;")]
	[InlineData("declare @t table ( Id int ); insert into @t values ( 1 );")]
	[InlineData("set local session_replication_role = replica;")]
	public void Changes_no_objects(string sql) => Assert.False(SchemaChangeDetector.ChangesObjects(sql));

	[Theory]
	[InlineData("alter table dbo.T add X int;", null, true)]
	[InlineData("select 1;", "alter table dbo.T add X int;", true)]
	[InlineData("select 1;", "insert into dbo.T values ( 1 );", false)]
	[InlineData("select 1;", null, false)]
	public void Test_and_its_setup_file_are_checked(string test, string? setup, bool expected)
	{
		TestItem testItem = new()
		{
			Name = "t.sql",
			FileData = new FileData { Content = test, RelativePath = "Tests/t.sql" },
			SetupFileData = setup is null ? null : new FileData { Content = setup, RelativePath = "Tests/setup.test.sql" }
		};

		Assert.Equal(expected, SchemaChangeDetector.ChangesObjects(testItem));
	}
}
