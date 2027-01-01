using DbLive.Adapter;
using DbLive.Deployers.Testing;
using DbLive.Testing;
using Microsoft.Data.SqlClient;

namespace DbLive.MSSQL.Tests;

/// <summary>
/// A test that expects an error (0099-03): <c>select 'error' as expect, '...' as message</c> before the act. The error reaches DbLive and
/// not a <c>catch</c> of the test, so it does not matter whether the procedure rolls back the transaction of the test or dooms it.
/// </summary>
public class SqlTestExpectedErrorTests(SqlServerIntegrationFixture fixture, ITestOutputHelper output)
	: SqlServerDbTests(fixture, output)
{
	private const string Tables = """
		create table dbo.Customers ( Id int not null constraint PK_Customers primary key );

		create table dbo.Users
		(
			Id int not null constraint PK_Users primary key,
			Name nvarchar(10) not null constraint CK_Users_Name check ( Name <> '' ),
			Email varchar(20) null constraint UQ_Users_Email unique,
			CustomerId int null constraint FK_Users_Customers references dbo.Customers ( Id )
		);

		create unique index IX_Users_Name on dbo.Users ( Name );

		-- SQL Server names these constraints.
		create table dbo.Unnamed
		(
			Id int not null primary key,
			Name nvarchar(10) not null check ( Name <> '' ),
			Email varchar(20) null unique,
			CustomerId int null references dbo.Customers ( Id )
		);
		""";

	// each procedure writes a row and rejects a negative ID; they differ in how they handle the error.
	private const string Write = "insert into dbo.Customers ( Id ) values ( @Id + 1000 ); if @Id < 0 throw 50001, 'Id must be positive.', 1;";

	private static readonly Dictionary<string, string> Code = new()
	{
		["NoHandler"] = $"create or alter proc dbo.NoHandler @Id int as {Write}",
		["RollbackHandler"] = $"""
			create or alter proc dbo.RollbackHandler @Id int as
			begin try
				begin transaction;
				{Write}
				commit;
			end try
			begin catch
				if @@trancount > 0 rollback;
				throw;
			end catch
			""",
		["XactAbort"] = $"create or alter proc dbo.XactAbort @Id int as set xact_abort on; {Write}",
		["XactAbortHandler"] = $"""
			create or alter proc dbo.XactAbortHandler @Id int as
			set xact_abort on;
			begin try {Write} end try
			begin catch throw; end catch
			""",
		["RaiserrorHandler"] = $"""
			create or alter proc dbo.RaiserrorHandler @Id int as
			set xact_abort on;
			begin try {Write} end try
			begin catch
				declare @Message nvarchar(4000) = error_message();
				raiserror(@Message, 16, 1);
			end catch
			""",
		["LeavesTransactionOpen"] = $"create or alter proc dbo.LeavesTransactionOpen @Id int as begin transaction; {Write} commit;",
		["TwoErrors"] = "create or alter proc dbo.TwoErrors as raiserror('first', 16, 1); throw 50002, 'second', 1;",
		["RowsThenError"] = $"create or alter proc dbo.RowsThenError @Id int as select 1 as a; select 2 as b; {Write}",
		["ErrorInRows"] = "create or alter proc dbo.ErrorInRows as select 10 / ( x - 2 ) as v from ( values (1), (2), (3) ) as t ( x );",
		["Swallows"] = $"""
			create or alter proc dbo.Swallows @Id int as
			set xact_abort on;
			begin try {Write} end try
			begin catch select 'failed' as Status; end catch
			""",
		// these catch an error that dooms the transaction and go on in it; dbo.Customers stands for a log of errors.
		["LogsError"] = "create or alter proc dbo.LogsError as set xact_abort on; begin try throw 50001, 'boom', 1; end try begin catch insert into dbo.Customers ( Id ) values ( 1 ); throw; end catch",
		["LogsAndSwallows"] = "create or alter proc dbo.LogsAndSwallows as set xact_abort on; begin try throw 50001, 'boom', 1; end try begin catch insert into dbo.Customers ( Id ) values ( 1 ); end catch",
		["LogsConversion"] = "create or alter proc dbo.LogsConversion as begin try insert into dbo.Customers ( Id ) values ( 'abc' ); end try begin catch insert into dbo.Customers ( Id ) values ( 1 ); throw; end catch",
		["RollsBackToSavepoint"] = "create or alter proc dbo.RollsBackToSavepoint as set xact_abort on; save transaction s; begin try throw 50001, 'boom', 1; end try begin catch rollback transaction s; throw; end catch",
		// it returns after its error, so SQL Server adds Msg 266 in a test.
		["RaiserrorAfterRollback"] = Handler("RaiserrorAfterRollback", "raiserror('boom', 16, 1);"),
		["Quote"] = "create or alter proc dbo.Quote as throw 50003, 'The user ''x'' isn''t found.', 1;",
		["Cyrillic"] = "create or alter proc dbo.Cyrillic as throw 50004, N'Имя обязательно.', 1;",
		["Lines"] = "create or alter proc dbo.Lines as declare @m nvarchar(100) = concat('first line', char(13), char(10), 'second line'); throw 50005, @m, 1;",
		["NoText"] = "create or alter proc dbo.NoText as throw 50006, '', 1;",
		["AddDate"] = "create or alter function dbo.AddDate ( @d date ) returns date as begin return dateadd(day, 1, @d); end",
		["AddOne"] = "create or alter function dbo.AddOne ( @i int ) returns int as begin return @i + 1; end",
		// a transaction of its own, committed before the error: the one of the test stays open.
		["Balanced"] = "create or alter proc dbo.Balanced as begin transaction; insert into dbo.Customers ( Id ) values ( 2 ); commit; throw 50001, 'boom', 1;",
		["RollbackThenCommit"] = Handler("RollbackThenCommit", "begin transaction; insert into dbo.Customers ( Id ) values ( 2 ); commit; throw;"),
		// it rolls back the transaction of its caller and says nothing.
		["Swallow"] = Handler("Swallow", ""),
		["SwallowThenThrow"] = "create or alter proc dbo.SwallowThenThrow as exec dbo.Swallow; throw 50001, 'boom', 1;",
		["RowsAndSwallowThenThrow"] = "create or alter proc dbo.RowsAndSwallowThenThrow as select 1 as a; exec dbo.Swallow; select 2 as b; throw 50001, 'boom', 1;",
		["CatchSwallow"] = "create or alter proc dbo.CatchSwallow as begin try exec dbo.Swallow; throw 50001, 'boom', 1; end try begin catch throw; end catch",
		["BeginThenSwallow"] = "create or alter proc dbo.BeginThenSwallow as begin transaction; exec dbo.Swallow; throw 50001, 'boom', 1;",
		// one procedure begins a transaction and another one commits it.
		["BeginOnly"] = "create or alter proc dbo.BeginOnly as begin transaction;",
		["CommitOnly"] = "create or alter proc dbo.CommitOnly as commit;",
		["BeginOnlyThenThrow"] = "create or alter proc dbo.BeginOnlyThenThrow as exec dbo.BeginOnly; throw 50001, 'boom', 1;",
		// these commit the transaction of their caller.
		["CommitsCaller"] = "create or alter proc dbo.CommitsCaller as insert into dbo.Customers ( Id ) values ( 2 ); if @@trancount > 0 commit; throw 50001, 'boom', 1;",
		["CommitsTwice"] = "create or alter proc dbo.CommitsTwice as begin transaction; insert into dbo.Customers ( Id ) values ( 2 ); commit; commit; throw 50001, 'boom', 1;",
		["CommitsAll"] = "create or alter proc dbo.CommitsAll as begin transaction; while @@trancount > 0 commit; throw 50001, 'boom', 1;",
		["CommitsAndBegins"] = "create or alter proc dbo.CommitsAndBegins as commit; begin transaction; insert into dbo.Customers ( Id ) values ( 2 ); throw 50001, 'boom', 1;",
		["CommitsWithXactAbort"] = "create or alter proc dbo.CommitsWithXactAbort as set xact_abort on; commit; insert into dbo.Customers ( Id ) values ( 2 ); throw 50001, 'boom', 1;",
	};

	// the usual handler: it rolls back the transaction, also the one of its caller, then runs the statements.
	private static string Handler(string name, string statements) => $"""
		create or alter proc dbo.{name} as
		begin try throw 50001, 'boom', 1; end try
		begin catch
			if @@trancount > 0 rollback;
			{statements}
		end catch
		""";

	private const string ExpectBoom = "select 'error' as expect, 'boom' as message;";

	private const string ExpectId = "select 'error' as expect, 'Id must be positive.' as message;";

	private const string DuplicateName = "insert into dbo.Users ( Id, Name, Email ) values ( 1, 'a', 'x' ), ( 2, 'a', 'y' );";

	private static TempProject CreateProject(Dictionary<string, string> tests)
	{
		TempProject project = new TempProject().AddFile("Migrations/001.migration.sql", Tables);
		foreach ((string name, string sql) in Code)
		{
			_ = project.AddFile($"Code/{name}.sql", sql);
		}
		foreach ((string name, string sql) in tests)
		{
			_ = project.AddFile($"Tests/{name}.sql", sql);
		}
		return project;
	}

	/// <summary>Deploys the project, runs its tests one by one and checks that none left a row.</summary>
	private async Task<Dictionary<string, TestRunResult>> RunAsync(DbLiveBuilder builder, IEnumerable<string> tests)
	{
		await builder.CreateDeployer().DeployAsync(DeployParameters.Default);
		IDbLiveTester tester = builder.CreateTester();

		Dictionary<string, TestRunResult> results = [];
		foreach (string test in tests)
		{
			results[test] = await tester.RunTestAsync(Output.WriteLine, $"Tests/{test}.sql");
		}

		Assert.Equal(0, await builder.GetRequiredService<IDbLiveDA>().ScalarAsync("""
			select (select count(*) from dbo.Customers) + (select count(*) from dbo.Users) + (select count(*) from dbo.Unnamed)
			"""));
		return results;
	}

	[Fact]
	public async Task Expected_error_passes_whatever_the_procedure_does_with_its_transaction()
	{
		const string arrange = "insert into dbo.Customers ( Id ) values ( 1 );";

		Dictionary<string, string> tests = new()
		{
			["no-handler"] = $"{arrange} {ExpectId} exec dbo.NoHandler @Id = -1;",
			["rollback-handler"] = $"{arrange} {ExpectId} exec dbo.RollbackHandler @Id = -1;",
			["xact-abort"] = $"{arrange} {ExpectId} exec dbo.XactAbort @Id = -1;",
			["xact-abort-handler"] = $"{arrange} {ExpectId} exec dbo.XactAbortHandler @Id = -1;",
			["raiserror-handler"] = $"{arrange} {ExpectId} exec dbo.RaiserrorHandler @Id = -1;",
			["leaves-transaction-open"] = $"{arrange} {ExpectId} exec dbo.LeavesTransactionOpen @Id = -1;",
			["balanced-commit"] = $"{arrange} select 'error' as expect, 'boom' as message; exec dbo.Balanced;",
			["raiserror-after-rollback"] = $"{arrange} {ExpectBoom} exec dbo.RaiserrorAfterRollback;",
			["rollback-to-savepoint"] = $"{arrange} {ExpectId} save transaction s; exec dbo.NoHandler @Id = 1; rollback transaction s; exec dbo.NoHandler @Id = -1;",
			["conversion"] = $"{arrange} select 'error' as expect, 'Conversion failed' as message, 245 as code; insert into dbo.Customers ( Id ) values ( 'abc' );",
			["code-as-number"] = $"{arrange} select 'error' as expect, 50001 as code; exec dbo.NoHandler @Id = -1;",
			["code-as-text"] = $"{arrange} select expect = 'error', code = '50001', message = 'must be'; exec dbo.NoHandler @Id = -1;",
			["two-parts-of-the-text"] = $"{arrange} select 'error' as expect, 'The user' as message, 'isn''t found' as message; exec dbo.Quote;",
			["rows-before-the-error"] = $"select 1 as arranged; {ExpectId} exec dbo.RowsThenError @Id = -1;",
			["error-in-rows"] = "select 'error' as expect, 'Divide by zero' as message; exec dbo.ErrorInRows;",
			// messages of PRINT and of a low severity are no errors, although they come first.
			["messages-before-the-error"] = "select 'error' as expect, 'boom' as message; print 'start'; raiserror('info', 10, 1) with nowait; throw 50001, 'boom', 1;",
			["first-of-two-errors"] = "select 'error' as expect, 'first' as message; exec dbo.TwoErrors;",
			["check"] = "select 'error' as expect, 'CK_Users_Name' as message; insert into dbo.Users ( Id, Name ) values ( 1, '' );",
			["foreign-key"] = "select 'error' as expect, 'FK_Users_Customers' as message; insert into dbo.Users ( Id, Name, CustomerId ) values ( 1, 'a', 5 );",
			["primary-key"] = "select 'error' as expect, 'PK_Users' as message; insert into dbo.Users ( Id, Name, Email ) values ( 1, 'a', 'x' ), ( 1, 'b', 'y' );",
			["unique-constraint"] = "select 'error' as expect, 'UQ_Users_Email' as message; insert into dbo.Users ( Id, Name, Email ) values ( 1, 'a', 'x' ), ( 2, 'b', 'x' );",
			["unique-index"] = $"select 'error' as expect, 'IX_Users_Name' as message; {DuplicateName}",
			// nothing after the error runs, so an assert there is not seen.
			["assert-after-the-act"] = $"{ExpectId} exec dbo.NoHandler @Id = -1; select 'rows' as assert; select 1 as a;",
		};

		using TempProject project = CreateProject(tests);
		Dictionary<string, TestRunResult> results = await RunAsync(CreateBuilder(project), tests.Keys);

		Assert.All(results, r =>
		{
			Assert.True(r.Value.IsSuccess, $"{r.Key}: {r.Value.ErrorMessage}");
			Assert.Null(r.Value.ErrorMessage);
			Assert.Null(r.Value.Exception);
		});
	}

	[Fact]
	public async Task Test_fails_when_the_expected_error_does_not_come()
	{
		const string anotherError = "The test raised another error than the expected one:";

		Dictionary<string, (string Sql, string Message)> tests = new()
		{
			["no-error"] = ($"{ExpectId} exec dbo.NoHandler @Id = 1;", "Expected an error, but the test ran without one."),
			["error-in-arrange"] = ($"exec dbo.NoHandler @Id = -1; {ExpectId} exec dbo.NoHandler @Id = -1;", "Id must be positive."),
			// the batch goes on after the violation, and the act raises the expected error.
			["violation-in-arrange"] = (
				$"insert into dbo.Users ( Id, Name ) values ( 1, '' ); {ExpectId} exec dbo.NoHandler @Id = -1;",
				"The INSERT statement conflicted with the CHECK constraint \"CK_Users_Name\"."
			),
			["violation-in-arrange-after-rows"] = (
				$"select 1 as a; insert into dbo.Users ( Id, Name ) values ( 1, '' ); {ExpectId} exec dbo.NoHandler @Id = -1;",
				"The INSERT statement conflicted with the CHECK constraint \"CK_Users_Name\"."
			),
			["another-error"] = (
				"select 'error' as expect, 'Id must be positive.' as message, 50001 as code; throw 50009, 'boom', 1;",
				$"""
				{anotherError}
				Expected message: Id must be positive.
				Expected code:    50001
				Actual message:   boom
				Actual code:      50009
				"""
			),
			["wrong-name"] = (
				$"{ExpectId} exec dbo.NoHandlr @Id = -1;",
				$"""
				{anotherError}
				Expected message: Id must be positive.
				Actual message:   Could not find stored procedure 'dbo.NoHandlr'.
				Actual code:      2812
				"""
			),
			["second-of-two-errors"] = (
				"select 'error' as expect, 'second' as message; exec dbo.TwoErrors;",
				$"""
				{anotherError}
				Expected message: second
				Actual message:   first
				Actual code:      50000
				"""
			),
			// the whole batch is one syntax error, the expect result set does not run.
			["syntax-error"] = ($"{ExpectId} exec dbo.NoHandler @Id = ;", "Incorrect syntax near ';'."),
			["expect-and-assert"] = ($"{ExpectId} exec dbo.NoHandler @Id = 1; select 'no-error' as assert;", "The test has both 'expect' and 'assert'."),
			["misspelled"] = (
				"select 'error' as expected, 'Id must be positive.' as message; exec dbo.NoHandler @Id = -1;",
				"""
				Id must be positive.
				A result set with the value 'error' looks like an expect result set, but its first column is named 'expected'.
				"""
			),
			["session-ended"] = ("select 'error' as expect, 'fatal' as message; raiserror('fatal', 20, 1) with log;", "fatal"),
		};

		using TempProject project = CreateProject(tests.ToDictionary(t => t.Key, t => t.Value.Sql));
		Dictionary<string, TestRunResult> results = await RunAsync(CreateBuilder(project), tests.Keys);

		Assert.All(results, r =>
		{
			Assert.False(r.Value.IsSuccess, r.Key);
			Assert.StartsWith(tests[r.Key].Message.ReplaceLineEndings(), r.Value.ErrorMessage?.ReplaceLineEndings());
		});
		_ = Assert.IsType<DbLiveSqlException>(results["another-error"].Exception);
	}

	/// <summary>
	/// After the handler rolled back the transaction, a test runs the code as the application does, without IMPLICIT_TRANSACTIONS (1009):
	/// the same first error, and the same rows stay. With the setting on, the last four hid a bug or failed for correct code.
	/// </summary>
	[Fact]
	public async Task Code_after_a_rollback_runs_as_in_the_application()
	{
		const string insert = "insert into dbo.Customers ( Id ) values ( 2 );";

		Dictionary<string, (string Statements, int FirstError, string[] RowsLeft)> handlers = new()
		{
			["Throw"] = ("throw;", 50001, []),
			// a row of a log: a usual and correct handler.
			["Log"] = ($"{insert} throw;", 50001, ["2"]),
			["LogInTransaction"] = ($"begin transaction; {insert} commit; throw;", 50001, ["2"]),
			["LogAndCommitIfOpen"] = ($"{insert} if @@trancount > 0 commit; throw;", 50001, ["2"]),
			["LogAndLeaveOpen"] = ($"begin transaction; {insert} throw;", 50001, []),
			["ThrowIfOpen"] = ($"{insert} if @@trancount > 0 throw 50009, 'open', 1; throw;", 50001, ["2"]),
			["Commit"] = ($"{insert} commit; throw;", 3902, ["2"]),
			["Rollback"] = ($"{insert} rollback; throw;", 3903, ["2"]),
			["Savepoint"] = ($"{insert} save transaction s; throw;", 628, ["2"]),
		};

		using TempProject project = CreateProject(handlers.ToDictionary(h => h.Key, h => $"insert into dbo.Customers ( Id ) values ( 1 ); {ExpectBoom} exec dbo.After{h.Key};"));
		foreach ((string name, (string statements, _, _)) in handlers)
		{
			_ = project.AddFile($"Code/After{name}.sql", Handler($"After{name}", statements));
		}
		DbLiveBuilder builder = CreateBuilder(project);
		IDbLiveDA da = builder.GetRequiredService<IDbLiveDA>();
		await builder.CreateDeployer().DeployAsync(DeployParameters.Default);
		IDbLiveTester tester = builder.CreateTester();

		foreach ((string name, (_, int firstError, string[] rowsLeft)) in handlers)
		{
			await using (SqlConnection cnn = new(DbCnnString))
			{
				await cnn.OpenAsync();
				await using SqlCommand cmd = new($"exec dbo.After{name};", cnn);
				SqlException error = await Assert.ThrowsAsync<SqlException>(() => cmd.ExecuteNonQueryAsync());
				Assert.Equal((name, firstError), (name, error.Errors[0].Number));
			}
			Assert.Equal(rowsLeft, await da.ListAsync("select Id from dbo.Customers"));
			await da.ExecuteSqlAsync("delete dbo.Customers;");

			TestRunResult result = await tester.RunTestAsync(Output.WriteLine, $"Tests/{name}.sql");

			Assert.Equal((name, firstError == 50001), (name, result.IsSuccess));
			if (!result.IsSuccess)
			{
				Assert.Contains("The test raised another error than the expected one:", result.ErrorMessage);
				Assert.Contains($"Actual code:      {firstError}", result.ErrorMessage);
			}
			Assert.Equal(rowsLeft, await da.ListAsync("select Id from dbo.Customers"));
			await da.ExecuteSqlAsync("delete dbo.Customers;");
		}
	}

	/// <summary>
	/// A procedure that rolls back the transaction of the test and does not rethrow gets Msg 266 from SQL Server, which the application
	/// does not get: it calls the procedure without a transaction. The test is compared with the next error (1009).
	/// </summary>
	[Fact]
	public async Task Msg_266_that_only_the_test_gets_is_not_the_error_of_the_code()
	{
		const string anotherError = "The test raised another error than the expected one:";
		string ended = UnitTestItemRunner.TransactionEndedMessage;

		Dictionary<string, (string Sql, string? Error)> tests = new()
		{
			["then-the-error"] = ($"{ExpectBoom} exec dbo.SwallowThenThrow;", null),
			["then-the-error-of-the-test"] = ($"{ExpectBoom} exec dbo.Swallow; throw 50001, 'boom', 1;", null),
			["twice"] = ($"{ExpectBoom} exec sys.sp_executesql N'exec dbo.Swallow;'; throw 50001, 'boom', 1;", null),
			["between-rows"] = ($"{ExpectBoom} exec dbo.RowsAndSwallowThenThrow;", null),
			["in-another-language"] = ($"set language German; {ExpectBoom} exec dbo.SwallowThenThrow;", null),
			["another-error"] = ($"{ExpectId} exec dbo.SwallowThenThrow;", $"{anotherError}\nExpected message: Id must be positive.\nActual message:   boom"),
			// no other error: the transaction ended, and that is all.
			["alone"] = ("exec dbo.Swallow; select 'no-error' as assert;", ended),
			["alone-after-rows"] = ("select 1 as a; exec dbo.Swallow; select 'no-error' as assert;", ended),
			// 1020: a message after it is no error of the code either.
			["alone-then-print"] = ("exec dbo.Swallow; print 'after'; select 'no-error' as assert;", ended),
			["alone-then-raiserror-10"] = ("exec dbo.Swallow; raiserror('after', 10, 1) with nowait; select 'no-error' as assert;", ended),
			["alone-then-null-warning"] = (
				"exec dbo.Swallow; declare @n int = ( select sum(x) from ( values (1), (null) ) as t ( x ) ); select 'no-error' as assert;",
				ended
			),
			["then-print-and-the-error"] = ($"{ExpectBoom} exec dbo.Swallow; print 'after'; throw 50001, 'boom', 1;", null),
			["alone-with-expect"] = ($"{ExpectBoom} exec dbo.Swallow;", ended),
			["alone-with-expect-of-it"] = ("select 'error' as expect, 266 as code; exec dbo.Swallow;", ended),
			// the try around the call catches Msg 266, so the code does not come to its own error.
			["caught"] = ($"{ExpectBoom} exec dbo.CatchSwallow;", ended),
			// before 'expect' it is an error of the arrange part: SqlClient gives no result sets then.
			["in-arrange"] = ($"exec dbo.Swallow; {ExpectBoom} throw 50001, 'boom', 1;", "Transaction count after EXECUTE"),
			// the application gets this one too: its count goes from 1 to 0.
			["of-an-own-transaction"] = ($"{ExpectBoom} exec dbo.BeginThenSwallow;", $"{anotherError}\nExpected message: boom\nActual message:   Transaction count after EXECUTE"),
		};

		using TempProject project = CreateProject(tests.ToDictionary(t => t.Key, t => t.Value.Sql));
		Dictionary<string, TestRunResult> results = await RunAsync(CreateBuilder(project), tests.Keys);

		Assert.All(results, r =>
		{
			string? error = tests[r.Key].Error;
			Assert.True(r.Value.IsSuccess == error is null, $"{r.Key}: {r.Value.ErrorMessage}");
			if (error is not null)
			{
				Assert.StartsWith(error, r.Value.ErrorMessage?.ReplaceLineEndings("\n"));
			}
		});
	}

	/// <summary>
	/// The application gets Msg 266 of a procedure that returns with a transaction open too. The test fails with the message of DbLive
	/// when the transaction is still open at its end, also when it expects the error.
	/// </summary>
	[Fact]
	public async Task Msg_266_of_a_transaction_left_open_is_an_error_of_the_code()
	{
		Dictionary<string, (string Sql, bool LeftOpen)> tests = new()
		{
			["left-open"] = ("exec dbo.BeginOnly; select 'no-error' as assert;", true),
			["left-open-then-the-error"] = ($"{ExpectBoom} exec dbo.BeginOnlyThenThrow;", true),
			["left-open-with-expect-of-it"] = ("select 'error' as expect, 266 as code; exec dbo.BeginOnly;", true),
			// passed before 3.0.0: IMPLICIT_TRANSACTIONS ON hides the error.
			["begin-and-commit"] = ("exec dbo.BeginOnly; exec dbo.CommitOnly; select 'no-error' as assert;", false),
			["commit-of-the-test"] = ("begin transaction; exec dbo.CommitOnly; select 'no-error' as assert;", false),
		};
		const string expected = "expected";

		using TempProject project = CreateProject(tests.ToDictionary(t => t.Key, t => t.Value.Sql))
			.AddFile($"Tests/{expected}.sql", "select 'error' as expect, 266 as code; exec dbo.BeginOnly; exec dbo.CommitOnly;");
		Dictionary<string, TestRunResult> results = await RunAsync(CreateBuilder(project), [.. tests.Keys, expected]);

		foreach ((string name, (_, bool leftOpen)) in tests)
		{
			TestRunResult result = results[name];
			Assert.False(result.IsSuccess, name);
			if (leftOpen)
			{
				Assert.StartsWith(UnitTestItemRunner.TransactionLeftOpenMessage + Environment.NewLine + "SQL Server error:", result.ErrorMessage);
				Assert.Contains("Msg 266,", result.ErrorMessage);
			}
			else
			{
				Assert.StartsWith("Transaction count after EXECUTE", result.ErrorMessage);
			}
			_ = Assert.IsType<DbLiveSqlException>(result.Exception);
		}
		Assert.True(results[expected].IsSuccess, results[expected].ErrorMessage);
	}

	/// <summary>
	/// A COMMIT of the transaction of the test before the error (0099-03-01): the committed rows stay for the other tests, so the test
	/// fails whether it expects the error or not. What ran after the COMMIT stays too, except in a transaction left open.
	/// </summary>
	[Theory]
	[InlineData("Serializable")]
	[InlineData("Snapshot")]
	public async Task Test_that_committed_its_transaction_before_the_error_fails(string isolationLevel)
	{
		const string arrange = "insert into dbo.Customers ( Id ) values ( 1 );";
		const string expect = "select 'error' as expect, 'boom' as message;";

		Dictionary<string, (string Sql, string[] RowsLeft, string Error)> tests = new()
		{
			["commit"] = ($"{arrange} {expect} commit; insert into dbo.Customers ( Id ) values ( 2 ); throw 50001, 'boom', 1;", ["1", "2"], "Msg 50001,"),
			["commit-in-arrange"] = ($"{arrange} commit; {expect} throw 50001, 'boom', 1;", ["1"], "Msg 50001,"),
			["procedure"] = ($"{arrange} {expect} exec dbo.CommitsCaller;", ["1", "2"], "Procedure: dbo.CommitsCaller"),
			["one-commit-too-many"] = ($"{arrange} {expect} exec dbo.CommitsTwice;", ["1", "2"], "Procedure: dbo.CommitsTwice"),
			["commit-of-all"] = ($"{arrange} {expect} exec dbo.CommitsAll;", ["1"], "Procedure: dbo.CommitsAll"),
			["commit-then-begin"] = ($"{arrange} {expect} exec dbo.CommitsAndBegins;", ["1"], "Procedure: dbo.CommitsAndBegins"),
			["commit-then-xact-abort"] = ($"{arrange} {expect} exec dbo.CommitsWithXactAbort;", ["1", "2"], "Procedure: dbo.CommitsWithXactAbort"),
			["commit-then-conversion"] = (
				$"{arrange} select 'error' as expect, 'Conversion failed' as message; commit; insert into dbo.Customers ( Id ) values ( 'abc' );",
				["1"],
				"Msg 245,"
			),
			["commit-then-rollback"] = ($"{arrange} {expect} commit; exec dbo.RollbackThenCommit;", ["1", "2"], "Procedure: dbo.RollbackThenCommit"),
			["user-without-rights"] = (
				$"{arrange} create user NoRights without login; {expect} execute as user = 'NoRights'; commit; throw 50001, 'boom', 1;",
				["1"],
				"Msg 50001,"
			),
			["without-expect"] = ($"{arrange} exec dbo.CommitsCaller; select 'no-error' as assert;", ["1", "2"], "Procedure: dbo.CommitsCaller"),
			["another-error-than-expected"] = ($"{arrange} {ExpectId} exec dbo.CommitsCaller;", ["1", "2"], "Procedure: dbo.CommitsCaller"),
		};

		using TempProject project = CreateProject(tests.ToDictionary(t => t.Key, t => t.Value.Sql))
			.AddFile("settings.json", $$"""{ "TestsTransactionIsolationLevel": "{{isolationLevel}}" }""");
		DbLiveBuilder builder = CreateBuilder(project);
		IDbLiveDA da = builder.GetRequiredService<IDbLiveDA>();
		await da.ExecuteSqlAsync($"alter database [{DbName}] set allow_snapshot_isolation on;");
		await builder.CreateDeployer().DeployAsync(DeployParameters.Default);
		IDbLiveTester tester = builder.CreateTester();

		foreach ((string name, (_, string[] rowsLeft, string error)) in tests)
		{
			TestRunResult result = await tester.RunTestAsync(Output.WriteLine, $"Tests/{name}.sql");

			Assert.False(result.IsSuccess, name);
			Assert.StartsWith(UnitTestItemRunner.TransactionCommittedMessage + Environment.NewLine + "SQL Server error:", result.ErrorMessage);
			Assert.Contains(error, result.ErrorMessage);
			_ = Assert.IsType<DbLiveSqlException>(result.Exception);
			Assert.Equal(rowsLeft, await da.ListAsync("select Id from dbo.Customers"));

			await da.ExecuteSqlAsync("delete dbo.Customers; drop user if exists NoRights;");
		}
	}

	/// <summary>
	/// The same for setup.test.sql, here in a <c>GO</c> batch of its own. An error without a COMMIT stays the error of the setup file, also
	/// when a handler rolled back the transaction.
	/// </summary>
	[Theory]
	[InlineData("insert into dbo.Customers ( Id ) values ( 1 );\ngo\nexec dbo.CommitsCaller;", new[] { "1", "2" }, "Procedure: dbo.CommitsCaller")]
	[InlineData("insert into dbo.Customers ( Id ) values ( 1 ); commit;\ngo\nthrow 50001, 'boom', 1;", new[] { "1" }, "The batch starts at line 3 of the file.")]
	[InlineData("insert into dbo.Customers ( Id ) values ( 1 ); exec dbo.RollbackHandler @Id = -1;", new string[0], null)]
	[InlineData("insert into dbo.Customers ( Id ) values ( 1 ); exec dbo.Balanced;", new string[0], null)]
	public async Task Setup_file_that_committed_the_transaction_before_its_error_says_so(string setup, string[] rowsLeft, string? errorAfterCommit)
	{
		using TempProject project = CreateProject(new() { ["test"] = "select 'no-error' as assert;" })
			.AddFile("Tests/setup.test.sql", setup);
		DbLiveBuilder builder = CreateBuilder(project);
		await builder.CreateDeployer().DeployAsync(DeployParameters.Default);

		TestRunResult result = await builder.CreateTester().RunTestAsync(Output.WriteLine, "Tests/test.sql");

		const string prefix = "Setup file error (Tests/setup.test.sql): ";
		Assert.False(result.IsSuccess);
		if (errorAfterCommit is null)
		{
			Assert.StartsWith(prefix, result.ErrorMessage);
			Assert.DoesNotContain("COMMIT", result.ErrorMessage);
		}
		else
		{
			Assert.StartsWith(prefix + UnitTestItemRunner.TransactionCommittedMessage + Environment.NewLine + "SQL Server error:", result.ErrorMessage);
			Assert.Contains(errorAfterCommit, result.ErrorMessage);
		}
		Assert.Equal(rowsLeft, await builder.GetRequiredService<IDbLiveDA>().ListAsync("select Id from dbo.Customers"));
	}

	[Fact]
	public async Task Test_that_committed_its_transaction_and_ran_out_of_time_fails_with_both()
	{
		using TempProject project = CreateProject(new() { ["timeout"] = "insert into dbo.Customers ( Id ) values ( 1 ); commit; waitfor delay '00:00:30';" })
			.AddFile("settings.json", """{ "UnitTestItemTimeout": "00:00:01" }""");
		DbLiveBuilder builder = CreateBuilder(project);
		await builder.CreateDeployer().DeployAsync(DeployParameters.Default);

		TestRunResult result = await builder.CreateTester().RunTestAsync(Output.WriteLine, "Tests/timeout.sql");

		Assert.False(result.IsSuccess);
		Assert.StartsWith(UnitTestItemRunner.TransactionCommittedMessage + Environment.NewLine + "Execution Timeout Expired.", result.ErrorMessage);
		_ = Assert.IsType<ExecutionTimeoutException>(result.Exception);
	}

	[Fact]
	public async Task Expected_error_of_a_test_that_ran_out_of_time_does_not_pass()
	{
		using TempProject project = new TempProject()
			.AddFile("settings.json", """{ "UnitTestItemTimeout": "00:00:01" }""")
			.AddFile("Tests/timeout.sql", "select 'error' as expect, 'Timeout' as message; waitfor delay '00:00:30';");

		DbLiveBuilder builder = CreateBuilder(project);
		await builder.CreateDeployer().DeployAsync(DeployParameters.Default);

		TestRunResult result = await builder.CreateTester().RunTestAsync(Output.WriteLine, "Tests/timeout.sql");

		Assert.False(result.IsSuccess);
		_ = Assert.IsType<ExecutionTimeoutException>(result.Exception);
	}

	[Fact]
	public async Task Expect_in_the_setup_file_does_nothing()
	{
		using TempProject project = CreateProject(new() { ["test"] = "exec dbo.NoHandler @Id = -1;", ["ok"] = "select 'no-error' as assert;" })
			.AddFile("Tests/setup.test.sql", ExpectId);

		Dictionary<string, TestRunResult> results = await RunAsync(CreateBuilder(project), ["test", "ok"]);

		Assert.Equal("Id must be positive.", results["test"].ErrorMessage);
		Assert.True(results["ok"].IsSuccess, results["ok"].ErrorMessage);
	}

	/// <summary>
	/// The failed test gives the line to paste, and with it the test passes, in another database too: the name of a test database is random,
	/// and so is the end of a constraint name that SQL Server generated.
	/// </summary>
	[Fact]
	public async Task Line_of_an_expect_without_an_error_makes_the_test_pass_in_another_database()
	{
		Dictionary<string, (string Act, string ExpectedLine)> tests = new()
		{
			["raised"] = ("exec dbo.RollbackHandler @Id = -1;", "'Id must be positive.' as message"),
			["quote"] = ("exec dbo.Quote;", "'The user ''x'' isn''t found.' as message"),
			["cyrillic"] = ("exec dbo.Cyrillic;", "N'Имя обязательно.' as message"),
			["lines"] = ("exec dbo.Lines;", "'first line' as message"),
			["no-text"] = ("exec dbo.NoText;", "'50006' as code"),
			["check"] = ("insert into dbo.Users ( Id, Name ) values ( 1, '' );", "'CK_Users_Name' as message"),
			["foreign-key"] = ("insert into dbo.Users ( Id, Name, CustomerId ) values ( 1, 'a', 5 );", "'FK_Users_Customers' as message"),
			["reference"] = ("delete dbo.Customers;", "'FK_Users_Customers' as message"),
			["primary-key"] = ("insert into dbo.Users ( Id, Name, Email ) values ( 1, 'a', 'x' ), ( 1, 'b', 'y' );", "'PK_Users' as message"),
			["unique-constraint"] = ("insert into dbo.Users ( Id, Name, Email ) values ( 1, 'a', 'x' ), ( 2, 'b', 'x' );", "'UQ_Users_Email' as message"),
			["unique-index"] = (DuplicateName, "'IX_Users_Name' as message"),
			["not-null"] = ("insert into dbo.Users ( Id, Name ) values ( 1, null );", "'Cannot insert the value NULL into column ''Name''' as message"),
			["truncated"] = ("insert into dbo.Users ( Id, Name ) values ( 1, '12345678901' );", "'.dbo.Users'', column ''Name''. Truncated value: ''1234567890''.' as message"),
			["unnamed-check"] = ("insert into dbo.Unnamed ( Id, Name ) values ( 1, '' );", "'CK__Unnamed__Name__' as message"),
			["unnamed-primary-key"] = ("insert into dbo.Unnamed ( Id, Name, Email ) values ( 1, 'a', 'x' ), ( 1, 'b', 'y' );", "'PK__Unnamed__' as message"),
			["unnamed-unique"] = ("insert into dbo.Unnamed ( Id, Name, Email ) values ( 1, 'a', 'x' ), ( 2, 'b', 'x' );", "'UQ__Unnamed__' as message"),
			["unnamed-foreign-key"] = ("insert into dbo.Unnamed ( Id, Name, CustomerId ) values ( 1, 'a', 5 );", "'FK__Unnamed__Custome__' as message"),
			// 1020
			["table-variable"] = ("declare @t table ( Id int primary key ); insert into @t values ( 1 ), ( 1 );", "'PK__#' as message"),
			["table-variable-truncated"] = (
				"declare @t table ( N varchar(3) ); insert into @t values ( 'abcdef' );",
				"'String or binary data would be truncated in table ''tempdb.dbo.#' as message"
			),
			["temporary-table-truncated"] = (
				"create table #orders ( N varchar(3) ); insert into #orders values ( 'abcdef' );",
				"'String or binary data would be truncated in table ''tempdb.dbo.#orders' as message"
			),
			["french-check"] = ("set language French; insert into dbo.Users ( Id, Name ) values ( 1, '' );", "'CK_Users_Name' as message"),
			["french-primary-key"] = ("set language French; insert into dbo.Customers ( Id ) values ( 1 ), ( 1 );", "'PK_Customers' as message"),
			["italian-foreign-key"] = (
				"set language Italian; insert into dbo.Users ( Id, Name, CustomerId ) values ( 1, 'a', 5 );",
				"'FK_Users_Customers' as message"
			),
			["czech-check"] = (
				"set language Czech; insert into dbo.Users ( Id, Name ) values ( 1, '' );",
				"N'Příkaz INSERT způsobil konflikt s omezením CHECK s názvem CK_Users_Name' as message"
			),
			["execute-denied"] = (
				"create user NoRights without login; execute as user = 'NoRights'; exec dbo.NoHandler @Id = -1;",
				"'The EXECUTE permission was denied on the object ''NoHandler'', database ''' as message"
			),
		};

		// the act of this one needs a row that refers to the customer.
		static string Arrange(string name) => name == "reference"
			? "insert into dbo.Customers ( Id ) values ( 1 ); insert into dbo.Users ( Id, Name, CustomerId ) values ( 1, 'a', 1 );"
			: "";

		using TempProject project = CreateProject(tests.ToDictionary(t => t.Key, t => $"{Arrange(t.Key)} select 'error' as expect; {t.Value.Act}"));
		Dictionary<string, TestRunResult> failed = await RunAsync(CreateBuilder(project), tests.Keys);

		Dictionary<string, string> pasted = [];
		foreach ((string name, TestRunResult result) in failed)
		{
			Assert.False(result.IsSuccess, name);
			Assert.StartsWith("The 'expect' result set gives neither 'message' nor 'code', so any error would pass the test.", result.ErrorMessage);

			string line = result.ErrorMessage!.ReplaceLineEndings("\n").Split('\n')[^1];
			Assert.Equal($"select 'error' as expect, {tests[name].ExpectedLine};", line);
			pasted[name] = $"{Arrange(name)} {line} {tests[name].Act}";
		}

		await using DbLiveBuilder otherDatabase = CreateBuilder().SetDbConnection(DbCnnString.SetRandomMsSqlDatabaseName());
		IDbLiveDA otherDA = otherDatabase.GetRequiredService<IDbLiveDA>();
		await otherDA.CreateDBAsync();
		try
		{
			// another object before the tables: the IDs of the objects differ, and the generated names with them.
			await otherDA.ExecuteSqlAsync("create table dbo.Other ( Id int not null primary key );");

			using TempProject pastedProject = CreateProject(pasted);
			Dictionary<string, TestRunResult> passed = await RunAsync(otherDatabase.SetScriptsFolder(pastedProject.Path), tests.Keys);
			Assert.All(passed, r => Assert.True(r.Value.IsSuccess, $"{r.Key}: {r.Value.ErrorMessage}"));
		}
		finally
		{
			await otherDA.DropDbAsync();
		}
	}

	[Fact]
	public async Task Expect_without_an_error_gives_no_line_for_an_error_of_the_call()
	{
		Dictionary<string, string> acts = new()
		{
			["wrong-name"] = "exec dbo.NoHandlr @Id = -1;",
			["missing-parameter"] = "exec dbo.NoHandler;",
			["wrong-parameter"] = "exec dbo.NoHandler @Idd = -1;",
			["too-many-parameters"] = "exec dbo.NoHandler -1, 2;",
			["no-parameters-taken"] = "exec dbo.TwoErrors 1;",
			["wrong-type"] = "exec dbo.NoHandler @Id = 'abc';",
			["too-large"] = "exec dbo.NoHandler @Id = 99999999999;",
			["wrong-table"] = "insert into dbo.Userz ( Id ) values ( 1 );",
			["wrong-function"] = "select dbo.AddTwo(1);",
			["function-wrong-type"] = "select dbo.AddOne('abc');",
			["function-too-large"] = "select dbo.AddOne(99999999999);",
			["function-wrong-date"] = "select dbo.AddDate('abc');",
			["function-date-out-of-range"] = "select dbo.AddDate(cast('2026-02-30' as datetime));",
		};

		using TempProject project = CreateProject(acts.ToDictionary(t => t.Key, t => $"select 'error' as expect; {t.Value}"));
		Dictionary<string, TestRunResult> results = await RunAsync(CreateBuilder(project), acts.Keys);

		Assert.All(results, r =>
		{
			Assert.False(r.Value.IsSuccess, r.Key);
			Assert.Contains("The test raised this error:", r.Value.ErrorMessage);
			Assert.Contains("It seems to come from the call itself and not from the code under test", r.Value.ErrorMessage);
			Assert.DoesNotContain("To expect it, write:", r.Value.ErrorMessage);
		});
	}

	/// <summary>
	/// After an error that dooms the transaction SQL Server allows only its rollback. Its own message says nothing about the cause:
	/// "Uncommittable transaction is detected at the end of the batch. The transaction is rolled back."
	/// </summary>
	[Fact]
	public async Task Caught_error_that_dooms_the_transaction_fails_with_the_message_of_DbLive()
	{
		static string Catch(string act, string handler) => $"begin try {act} end try begin catch {handler} end catch;";
		const string noError = "select 'no-error' as assert;";

		Dictionary<string, string> caught = new()
		{
			["catch-then-select"] = $"{Catch("exec dbo.XactAbort @Id = -1;", "select error_message() as Error;")} {noError}",
			["catch-then-write"] = $"{Catch("exec dbo.XactAbort @Id = -1;", "insert into dbo.Customers ( Id ) values ( 1 );")} {noError}",
			["conversion"] = $"{Catch("insert into dbo.Customers ( Id ) values ( 'abc' );", "select error_message() as Error;")} {noError}",
			["code-catches"] = $"exec dbo.Swallows @Id = -1; {noError}",
			// no error of the act to compare, only the one of its transaction.
			["code-catches-expected-error"] = $"{ExpectId} exec dbo.Swallows @Id = -1;",
		};
		Dictionary<string, string> notCaught = new()
		{
			["not-caught"] = $"exec dbo.XactAbort @Id = -1; {noError}",
			["not-caught-handler"] = $"exec dbo.XactAbortHandler @Id = -1; {noError}",
		};

		using TempProject project = CreateProject(caught.Concat(notCaught).ToDictionary(t => t.Key, t => t.Value))
			.AddFile("Tests/Setup/setup.test.sql", Catch("exec dbo.XactAbort @Id = -1;", "print error_message();"))
			.AddFile("Tests/Setup/test.sql", noError);
		Dictionary<string, TestRunResult> results = await RunAsync(CreateBuilder(project), [.. caught.Keys, .. notCaught.Keys, "Setup/test"]);

		foreach (string name in caught.Keys)
		{
			Assert.False(results[name].IsSuccess, name);
			Assert.StartsWith(UnitTestItemRunner.CaughtUncommittableErrorMessage + Environment.NewLine + "SQL Server error:", results[name].ErrorMessage);
			Assert.Contains("Msg 3998", results[name].ErrorMessage);
			_ = Assert.IsType<DbLiveSqlException>(results[name].Exception);
		}
		Assert.Contains("Msg 3930", results["catch-then-write"].ErrorMessage);
		Assert.StartsWith(
			$"Setup file error (Tests/Setup/setup.test.sql): {UnitTestItemRunner.CaughtUncommittableErrorMessage}",
			results["Setup/test"].ErrorMessage
		);

		Assert.All(notCaught.Keys, name => Assert.Equal("Id must be positive.", results[name].ErrorMessage));
	}

	/// <summary>
	/// The code goes on in the doomed transaction, and SQL Server raises Msg 3930 or 3931, the same for every error that the code caught.
	/// A test that expected it would pass on any of them, so DbLive gives no line to paste, and a line with its text does not pass (1026).
	/// </summary>
	[Theory]
	[InlineData("LogsError", 3930)]
	[InlineData("LogsAndSwallows", 3930)]
	[InlineData("LogsConversion", 3930)]
	[InlineData("RollsBackToSavepoint", 3931)]
	public async Task Error_of_a_doomed_transaction_cannot_be_expected(string procedure, int number)
	{
		Dictionary<string, string> tests = new()
		{
			["expect-alone"] = $"select 'error' as expect; exec dbo.{procedure};",
			["expect-boom"] = $"{ExpectBoom} exec dbo.{procedure};",
			["expect-text-of-the-transaction"] = $"select 'error' as expect, 'The current transaction cannot be committed' as message; exec dbo.{procedure};",
			["expect-code-of-the-transaction"] = $"select 'error' as expect, {number} as code; exec dbo.{procedure};",
			["no-error"] = $"exec dbo.{procedure}; select 'no-error' as assert;",
		};

		using TempProject project = CreateProject(tests)
			.AddFile("Tests/Setup/setup.test.sql", $"exec dbo.{procedure};")
			.AddFile("Tests/Setup/test.sql", "select 'no-error' as assert;");
		Dictionary<string, TestRunResult> results = await RunAsync(CreateBuilder(project), [.. tests.Keys, "Setup/test"]);

		Assert.All(results, r =>
		{
			string setup = r.Key == "Setup/test" ? "Setup file error (Tests/Setup/setup.test.sql): " : "";
			Assert.False(r.Value.IsSuccess, r.Key);
			Assert.StartsWith(
				$"{setup}{UnitTestItemRunner.CaughtUncommittableErrorMessage}{Environment.NewLine}SQL Server error:",
				r.Value.ErrorMessage
			);
			Assert.Contains($"Msg {number}", r.Value.ErrorMessage);
		});
	}

	[Fact]
	public async Task Migration_with_a_caught_error_that_dooms_the_transaction_keeps_the_text_of_the_server()
	{
		using TempProject project = new TempProject()
			.AddFile("Migrations/001.migration.sql", """
				set xact_abort on;
				begin try throw 50001, 'boom', 1; end try
				begin catch print error_message(); end catch
				""");

		MigrationDeploymentException ex = await Assert.ThrowsAsync<MigrationDeploymentException>(
			() => CreateBuilder(project).CreateDeployer().DeployAsync(DeployParameters.Default));

		Assert.Contains("Uncommittable transaction is detected", ex.ToString());
		Assert.DoesNotContain("as expect", ex.ToString());
	}
}
