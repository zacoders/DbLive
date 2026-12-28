using DbLive.Adapter;
using DbLive.Deployers.Testing;
using DbLive.Testing;

namespace DbLive.MSSQL.Tests;

/// <summary>
/// A ROLLBACK without a savepoint name ends the transaction of the test, also inside a procedure: the usual CATCH block
/// with <c>if @@trancount &gt; 0 rollback</c> does it. The next statements of the test run in autocommit mode, as in the application, and
/// are committed at once, and Transaction.Current stays Active. The test fails. In setup.test.sql, which runs with IMPLICIT_TRANSACTIONS
/// on, the next statements are rolled back.
/// </summary>
public class SqlTestTransactionTests(SqlServerIntegrationFixture fixture, ITestOutputHelper output)
	: SqlServerDbTests(fixture, output)
{
	private const string Table = "create table dbo.T ( Id int not null primary key, Note nvarchar(4000) not null );";

	// the usual error handler: it rolls back the transaction of the caller too.
	private const string RollbackProc = """
		create or alter proc dbo.Fail
		as
		begin
			begin try
				begin transaction;
				insert into dbo.T ( Id, Note ) values ( 1, 'fail' );
				throw 50000, 'boom', 1;
				commit;
			end try
			begin catch
				if @@trancount > 0 rollback;
				throw;
			end catch
		end
		""";

	// inside a transaction of its caller it rolls back to its own savepoint only.
	private const string SavepointProc = """
		create or alter proc dbo.AddOrder
			@Id int
		as
		begin
			declare @trancount int = @@trancount;
			begin try
				if @trancount = 0 begin transaction;
				else save transaction AddOrder;

				insert into dbo.T ( Id, Note ) values ( @Id, 'order' );
				if @Id < 0 throw 50000, 'Id must be positive.', 1;

				if @trancount = 0 commit;
			end try
			begin catch
				if xact_state() = -1 or ( xact_state() = 1 and @trancount = 0 ) rollback;
				else if xact_state() = 1 rollback transaction AddOrder;
				throw;
			end catch
		end
		""";

	private const string CatchRollback = """
		begin try
			exec dbo.Fail;
		end try
		begin catch
			insert into dbo.T ( Id, Note ) values ( 200, error_message() );
		end catch
		""";

	[Theory]
	// the code under test rolls back the transaction, and the test goes on: its assertion passes on data it did not prepare. What it
	// writes after the rollback stays.
	[InlineData("Tests/code.sql", $$"""
		insert into dbo.T ( Id, Note ) values ( 100, 'arrange' );
		{{CatchRollback}}
		select count(*) as cnt from dbo.T where Id = 200;
		select assert = 'rows';
		select 1 as cnt;
		""", new[] { "200" })]
	// a test that turns IMPLICIT_TRANSACTIONS on itself leaves its last transaction open.
	[InlineData("Tests/implicit.sql", $"set implicit_transactions on; {CatchRollback}", new string[0])]
	// setup.test.sql ends the transaction: the test does not run.
	[InlineData("Tests/Setup/plain.sql", "insert into dbo.T ( Id, Note ) values ( 300, 'test' );", new string[0])]
	// what the test committed stays.
	[InlineData("Tests/commit.sql", "insert into dbo.T ( Id, Note ) values ( 200, 'test' ); commit;", new[] { "200" })]
	public async Task Test_that_ends_its_transaction_fails(string testPath, string test, string[] rowsLeft)
	{
		using TempProject project = CreateProject()
			.AddFile(testPath, test)
			.AddFile("Tests/Setup/setup.test.sql", CatchRollback);

		DbLiveBuilder builder = CreateBuilder(project);
		await builder.CreateDeployer().DeployAsync(DeployParameters.Default);

		TestRunResult result = await builder.CreateTester().RunTestAsync(Output.WriteLine, testPath);

		Assert.False(result.IsSuccess);
		Assert.Equal(UnitTestItemRunner.TransactionEndedMessage, result.ErrorMessage);

		Assert.Equal(rowsLeft, await builder.GetRequiredService<IDbLiveDA>().ListAsync("select Id from dbo.T"));
	}

	[Fact]
	public async Task Error_path_of_a_procedure_that_rolls_back_to_its_savepoint_passes_and_leaves_nothing()
	{
		using TempProject project = CreateProject()
			.AddFile("Tests/add-order-error.sql", """
				insert into dbo.T ( Id, Note ) values ( 100, 'arrange' );

				begin try
					exec dbo.AddOrder @Id = -1;
					throw 50001, 'Expected an error.', 1;
				end try
				begin catch
					if error_number() = 50001 throw;
					select error_message() as Error;
				end catch

				select Id, Note from dbo.T order by Id;

				select assert = 'rows';
				select 'Id must be positive.' as Error;
				select 100 as Id, 'arrange' as Note;
				""");

		DbLiveBuilder builder = CreateBuilder(project);
		await builder.CreateDeployer().DeployAsync(DeployParameters.Default);

		TestRunResult result = await builder.CreateTester().RunTestAsync(Output.WriteLine, "Tests/add-order-error.sql");

		Assert.True(result.IsSuccess, result.ErrorMessage);
		Assert.Empty(await builder.GetRequiredService<IDbLiveDA>().ListAsync("select Id from dbo.T"));
	}

	/// <summary>
	/// A test runs without IMPLICIT_TRANSACTIONS, as the application does, also after a setup.test.sql, which runs with it (1009). For the
	/// other scripts see <c>ScriptEndsTransactionTests.Implicit_transactions_are_on_only_for_a_script_in_a_transaction</c>.
	/// </summary>
	[Fact]
	public async Task Implicit_transactions_are_on_for_the_setup_file_and_off_for_the_test()
	{
		using TempProject project = CreateProject()
			.AddFile("Tests/setup.test.sql", "insert into dbo.T ( Id, Note ) values ( 1, iif(@@options & 2 = 2, 'on', 'off') );")
			.AddFile("Tests/options.sql", """
				insert into dbo.T ( Id, Note ) values ( 2, iif(@@options & 2 = 2, 'on', 'off') );
				select Id, Note from dbo.T order by Id;
				select assert = 'rows';
				select Id, Note from ( values ( 1, N'on' ), ( 2, N'off' ) ) as t ( Id, Note );
				""");

		DbLiveBuilder builder = CreateBuilder(project);
		await builder.CreateDeployer().DeployAsync(DeployParameters.Default);

		TestRunResult result = await builder.CreateTester().RunTestAsync(Output.WriteLine, "Tests/options.sql");

		Assert.True(result.IsSuccess, result.ErrorMessage);
		Assert.Empty(await builder.GetRequiredService<IDbLiveDA>().ListAsync("select Id from dbo.T"));
	}

	/// <summary>
	/// SQL Server kills a pooled session that a test left under another user, when the next test gets it. The rollback of the scope takes
	/// the session out of the pool, so DbLive leaves the transaction of a test that kept it to the scope.
	/// </summary>
	[Theory]
	[InlineData("select 'no-error' as assert;")]
	[InlineData("select 'error' as expect, 'boom' as message; throw 50001, 'boom', 1;")]
	public async Task Test_that_does_not_revert_its_execute_as_does_not_break_the_next_test(string test)
	{
		using TempProject project = CreateProject()
			.AddFile("Tests/execute-as.sql", $"create user NoRights without login; execute as user = 'NoRights'; {test}")
			.AddFile("Tests/next.sql", "select 'no-error' as assert;");

		DbLiveBuilder builder = CreateBuilder(project);
		await builder.CreateDeployer().DeployAsync(DeployParameters.Default);
		IDbLiveTester tester = builder.CreateTester();

		foreach (string path in new[] { "Tests/execute-as.sql", "Tests/next.sql", "Tests/execute-as.sql", "Tests/next.sql" })
		{
			TestRunResult result = await tester.RunTestAsync(Output.WriteLine, path);
			Assert.True(result.IsSuccess, $"{path}: {result.ErrorMessage}");
		}
	}

	private static TempProject CreateProject()
	{
		return new TempProject()
			.AddFile("Migrations/001.migration.sql", Table)
			.AddFile("Code/dbo/Fail.sql", RollbackProc)
			.AddFile("Code/dbo/AddOrder.sql", SavepointProc);
	}
}
