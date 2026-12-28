using DbLive.Adapter;
using DbLive.Deployers.Testing;
using DbLive.Testing;

namespace DbLive.PostgreSQL.Tests;

/// <summary>
/// A test that expects an error (0099-03): <c>select 'error' as expect, '...' as message</c> before the act. See the tests of the same
/// name of SQL Server.
/// </summary>
public class SqlTestExpectedErrorTests(PostgreSqlFixture fixture, ITestOutputHelper output)
	: PostgreSqlDbTests(fixture, output)
{
	private const string Tables = """
		create type mood as enum ( 'happy' );
		create domain positive as int constraint positive_ck check ( value > 0 );
		create table customers ( id int primary key );
		create table users
		(
			id int primary key,
			name varchar(10) not null constraint ck_users_name check ( name <> '' ),
			email text constraint uq_users_email unique,
			customer_id int constraint fk_users_customers references customers,
			nick text constraint uq_users_nick unique deferrable initially deferred
		);
		create unique index ix_users_name on users ( name );
		""";

	private static readonly Dictionary<string, string> Code = new()
	{
		["add_order"] = """
			create or replace procedure add_order(id int) language plpgsql as $$
			begin
				insert into customers values (add_order.id + 1000);
				if add_order.id < 0 then raise exception 'id must be positive'; end if;
			end $$;
			""",
		["check_id"] = """
			create or replace function check_id(id int) returns int language plpgsql as $$
			begin
				if check_id.id < 0 then raise exception 'id % isn''t positive', check_id.id using errcode = 'AB001'; end if;
				return check_id.id;
			end $$;
			""",
		["rows_then_error"] = """
			create or replace function rows_then_error() returns setof int language plpgsql as $$
			begin
				return next 1;
				raise exception 'after the rows';
			end $$;
			""",
		["take_date"] = "create or replace procedure take_date(d date) language plpgsql as $$ begin null; end $$;",
		["take_mood"] = "create or replace procedure take_mood(m mood) language plpgsql as $$ begin null; end $$;",
		["take_positive"] = "create or replace procedure take_positive(p positive) language plpgsql as $$ begin null; end $$;",
		["no_text"] = "create or replace procedure no_text() language plpgsql as $$ begin raise exception ''; end $$;",
		["other_text"] = """
			create or replace procedure other_text() language plpgsql as $$
			begin
				raise exception 'taken' using errcode = 'unique_violation', constraint = 'some_name';
			end $$;
			""",
		["lines"] = """
			create or replace procedure lines() language plpgsql as $$
			begin
				raise exception using message = concat('first line', chr(13), chr(10), 'second line');
			end $$;
			""",
		["commits"] = "create or replace procedure commits() language plpgsql as $$ begin commit; end $$;",
		["cyrillic"] = "create or replace procedure cyrillic() language plpgsql as $$ begin raise exception 'Имя обязательно'; end $$;",
	};

	private const string ExpectId = "select 'error' as expect, 'id must be positive' as message;";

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

		Assert.Equal(0, await builder.GetRequiredService<IDbLiveDA>().ScalarAsync(
			"select (select count(*) from customers) + (select count(*) from users)"));
		return results;
	}

	[Fact]
	public async Task Expected_error_passes()
	{
		const string arrange = "insert into customers values (1);";

		Dictionary<string, string> tests = new()
		{
			["procedure"] = $"{arrange} {ExpectId} call add_order(-1);",
			["function"] = $"{arrange} select 'error' as expect, 'isn''t positive' as message, 'AB001' as code; select check_id(-1);",
			["two-parts-of-the-text"] = $"{arrange} select 'error' as expect, 'id ' as message, 'isn''t positive' as message; select check_id(-1);",
			["code"] = $"{arrange} select 'error' as expect, 'P0001' as code; call add_order(-1);",
			["do-block"] = $"{arrange} {ExpectId} do $$ declare id int := -1; begin call add_order(id); end $$;",
			["rollback-to-savepoint"] = $"{arrange} {ExpectId} savepoint s; call add_order(1); rollback to savepoint s; call add_order(-1);",
			// a procedure cannot commit the transaction of its caller.
			["rollback-in-procedure"] = $"{arrange} select 'error' as expect, '2D000' as code; do $$ begin rollback; end $$;",
			["commit-in-procedure"] = $"{arrange} select 'error' as expect, 'invalid transaction termination' as message, '2D000' as code; call commits();",
			["rows-before-the-error"] = "select 1 as arranged; select 'error' as expect, 'after the rows' as message; select 2 as a; select * from rows_then_error();",
			["check"] = "select 'error' as expect, 'ck_users_name' as message; insert into users (id, name) values (1, '');",
			["foreign-key"] = "select 'error' as expect, 'fk_users_customers' as message; insert into users (id, name, customer_id) values (1, 'a', 5);",
			["primary-key"] = "select 'error' as expect, 'users_pkey' as message; insert into users (id, name) values (1, 'a'), (1, 'b');",
			["unique-constraint"] = "select 'error' as expect, 'uq_users_email' as message; insert into users (id, name, email) values (1, 'a', 'x'), (2, 'b', 'x');",
			["unique-index"] = "select 'error' as expect, 'ix_users_name' as message; insert into users (id, name) values (1, 'a'), (2, 'a');",
			["deferred-constraint"] = "select 'error' as expect, 'uq_users_nick' as message; insert into users (id, name, nick) values (1, 'a', 'x'), (2, 'b', 'x'); set constraints all immediate;",
			// nothing after the error runs, so an assert there is not seen.
			["assert-after-the-act"] = $"{ExpectId} call add_order(-1); select 'rows' as assert; select 1 as a;",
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

	/// <summary>
	/// A COMMIT of the transaction of the test before the error (0099-03-01): the committed rows stay for the other tests, so the test
	/// fails whether it expects the error or not. A ROLLBACK fails it too (1009), also when nothing stays: only the test itself or its setup
	/// file can have run it. What ran after the end without a COMMIT of its own is rolled back.
	/// </summary>
	[Fact]
	public async Task Test_that_ended_its_transaction_before_the_error_fails()
	{
		const string arrange = "insert into customers values (1);";
		const string insert = "insert into customers values (2);";

		Dictionary<string, (string Sql, string[] RowsLeft)> tests = new()
		{
			["commit"] = ($"{arrange} {ExpectId} commit; {insert} call add_order(-1);", ["1"]),
			["commit-in-arrange"] = ($"{arrange} commit; {ExpectId} call add_order(-1);", ["1"]),
			["begin-commit"] = ($"begin; {arrange} commit; {ExpectId} call add_order(-1);", ["1"]),
			["commit-then-begin"] = ($"{arrange} {ExpectId} commit; begin; {insert} call add_order(-1);", ["1"]),
			["commit-and-chain"] = ($"{arrange} {ExpectId} commit and chain; {insert} call add_order(-1);", ["1"]),
			["without-expect"] = ($"{arrange} commit; call add_order(-1); select 'no-error' as assert;", ["1"]),
			["another-error-than-expected"] = ($"{arrange} select 'error' as expect, 'boom' as message; commit; call add_order(-1);", ["1"]),
			["rollback"] = ($"{arrange} {ExpectId} rollback; call add_order(-1);", []),
			["rollback-then-insert"] = ($"{arrange} {ExpectId} rollback; {insert} call add_order(-1);", []),
			["rollback-insert-commit"] = ($"{arrange} {ExpectId} rollback; {insert} commit; call add_order(-1);", ["2"]),
			["rollback-begin-insert"] = ($"{arrange} {ExpectId} rollback; begin; {insert} call add_order(-1);", []),
			["rollback-begin-commit"] = ($"{arrange} {ExpectId} rollback; begin; {insert} commit; call add_order(-1);", ["2"]),
			["rollback-begin-commit-begin"] = ($"{arrange} {ExpectId} rollback; begin; {insert} commit; begin; call add_order(-1);", ["2"]),
			["rollback-and-chain"] = ($"{arrange} {ExpectId} rollback and chain; {insert} commit; call add_order(-1);", ["2"]),
			["rollback-without-expect"] = ($"{arrange} rollback; call add_order(-1); select 'no-error' as assert;", []),
		};

		using TempProject project = CreateProject(tests.ToDictionary(t => t.Key, t => t.Value.Sql));
		DbLiveBuilder builder = CreateBuilder(project);
		IDbLiveDA da = builder.GetRequiredService<IDbLiveDA>();
		await builder.CreateDeployer().DeployAsync(DeployParameters.Default);
		IDbLiveTester tester = builder.CreateTester();

		foreach ((string name, (_, string[] rowsLeft)) in tests)
		{
			TestRunResult result = await tester.RunTestAsync(Output.WriteLine, $"Tests/{name}.sql");

			Assert.False(result.IsSuccess, name);
			Assert.StartsWith(UnitTestItemRunner.TransactionCommittedMessage + Environment.NewLine + "PostgreSQL error:", result.ErrorMessage);
			Assert.Contains("Message: P0001: id must be positive", result.ErrorMessage);
			_ = Assert.IsType<DbLiveSqlException>(result.Exception);
			Assert.Equal(rowsLeft, await da.ListAsync("select id::text from customers"));

			await da.ExecuteSqlAsync("delete from customers;");
		}
	}

	/// <summary>The same for setup.test.sql. An error in the transaction of the test stays the error of the setup file.</summary>
	[Theory]
	[InlineData("insert into customers values (1); commit; insert into customers values (2); call add_order(-1);", new[] { "1" }, true)]
	[InlineData("insert into customers values (1); rollback; begin; insert into customers values (2); commit; call add_order(-1);", new[] { "2" }, true)]
	[InlineData("insert into customers values (1); rollback; call add_order(-1);", new string[0], true)]
	[InlineData("insert into customers values (1); call add_order(-1);", new string[0], false)]
	public async Task Setup_file_that_ended_the_transaction_before_its_error_says_so(string setup, string[] rowsLeft, bool ended)
	{
		using TempProject project = CreateProject(new() { ["test"] = "select 'no-error' as assert;" })
			.AddFile("Tests/setup.test.sql", setup);
		DbLiveBuilder builder = CreateBuilder(project);
		await builder.CreateDeployer().DeployAsync(DeployParameters.Default);

		TestRunResult result = await builder.CreateTester().RunTestAsync(Output.WriteLine, "Tests/test.sql");

		const string prefix = "Setup file error (Tests/setup.test.sql): ";
		Assert.False(result.IsSuccess);
		if (ended)
		{
			Assert.StartsWith(prefix + UnitTestItemRunner.TransactionCommittedMessage + Environment.NewLine + "PostgreSQL error:", result.ErrorMessage);
			Assert.Contains("Message: P0001: id must be positive", result.ErrorMessage);
		}
		else
		{
			Assert.Equal(prefix + "P0001: id must be positive", result.ErrorMessage!.ReplaceLineEndings("\n").Split('\n')[0]);
			Assert.DoesNotContain("COMMIT", result.ErrorMessage);
		}
		Assert.Equal(rowsLeft, await builder.GetRequiredService<IDbLiveDA>().ListAsync("select id::text from customers"));
	}

	[Fact]
	public async Task Test_that_committed_its_transaction_and_ran_out_of_time_fails_with_both()
	{
		using TempProject project = CreateProject(new() { ["timeout"] = "insert into customers values (1); commit; select pg_sleep(30);" })
			.AddFile("settings.json", """{ "UnitTestItemTimeout": "00:00:01" }""");
		DbLiveBuilder builder = CreateBuilder(project);
		await builder.CreateDeployer().DeployAsync(DeployParameters.Default);

		TestRunResult result = await builder.CreateTester().RunTestAsync(Output.WriteLine, "Tests/timeout.sql");

		Assert.False(result.IsSuccess);
		Assert.StartsWith(UnitTestItemRunner.TransactionCommittedMessage + Environment.NewLine + "Execution Timeout Expired.", result.ErrorMessage);
		_ = Assert.IsType<ExecutionTimeoutException>(result.Exception);
	}

	[Fact]
	public async Task Test_fails_when_the_expected_error_does_not_come()
	{
		const string anotherError = "The test raised another error than the expected one:";

		Dictionary<string, (string Sql, string Message)> tests = new()
		{
			["no-error"] = ($"{ExpectId} call add_order(1);", "Expected an error, but the test ran without one."),
			// checked at the commit, which a test never reaches.
			["deferred-constraint"] = (
				"select 'error' as expect, 'uq_users_nick' as message; insert into users (id, name, nick) values (1, 'a', 'x'), (2, 'b', 'x');",
				"Expected an error, but the test ran without one."
			),
			["error-in-arrange"] = ($"call add_order(-1); {ExpectId} call add_order(-1);", "P0001: id must be positive"),
			["another-error"] = (
				"select 'error' as expect, 'id must be positive' as message, 'P0001' as code; select check_id(-1);",
				$"""
				{anotherError}
				Expected message: id must be positive
				Expected code:    P0001
				Actual message:   id -1 isn't positive
				Actual code:      AB001
				"""
			),
			["wrong-name"] = (
				$"{ExpectId} call add_ordr(-1);",
				$"""
				{anotherError}
				Expected message: id must be positive
				Actual message:   procedure add_ordr(integer) does not exist
				Actual code:      42883
				"""
			),
			["syntax-error"] = (
				$"{ExpectId} cal add_order(-1);",
				$"""
				{anotherError}
				Expected message: id must be positive
				Actual message:   syntax error at or near "cal"
				Actual code:      42601
				"""
			),
			["expect-and-assert"] = ($"{ExpectId} call add_order(1); select 'no-error' as assert;", "The test has both 'expect' and 'assert'."),
			["misspelled"] = (
				"select 'error'::text, 'id must be positive' as message; call add_order(-1);",
				"P0001: id must be positive"
			),
			["session-ended"] = (
				"select 'error' as expect, 'terminating connection' as message; select pg_terminate_backend(pg_backend_pid());",
				"57P01: terminating connection due to administrator command"
			),
		};

		using TempProject project = CreateProject(tests.ToDictionary(t => t.Key, t => t.Value.Sql));
		Dictionary<string, TestRunResult> results = await RunAsync(CreateBuilder(project), tests.Keys);

		Assert.All(results, r =>
		{
			Assert.False(r.Value.IsSuccess, r.Key);
			Assert.StartsWith(tests[r.Key].Message.ReplaceLineEndings(), r.Value.ErrorMessage?.ReplaceLineEndings());
		});
		_ = Assert.IsType<DbLiveSqlException>(results["another-error"].Exception);
		Assert.Contains("looks like an expect result set, but its first column is named 'text'.", results["misspelled"].ErrorMessage);
	}

	[Fact]
	public async Task Expected_error_of_a_test_that_ran_out_of_time_does_not_pass()
	{
		using TempProject project = new TempProject()
			.AddFile("settings.json", """{ "UnitTestItemTimeout": "00:00:01" }""")
			.AddFile("Tests/timeout.sql", "select 'error' as expect, 'cancel' as message; select pg_sleep(30);");

		DbLiveBuilder builder = CreateBuilder(project);
		await builder.CreateDeployer().DeployAsync(DeployParameters.Default);

		TestRunResult result = await builder.CreateTester().RunTestAsync(Output.WriteLine, "Tests/timeout.sql");

		Assert.False(result.IsSuccess);
		_ = Assert.IsType<ExecutionTimeoutException>(result.Exception);
	}

	[Fact]
	public async Task Expect_in_the_setup_file_does_nothing()
	{
		using TempProject project = CreateProject(new() { ["test"] = "call add_order(-1);", ["ok"] = "select 'no-error' as assert;" })
			.AddFile("Tests/setup.test.sql", ExpectId);

		Dictionary<string, TestRunResult> results = await RunAsync(CreateBuilder(project), ["test", "ok"]);

		Assert.StartsWith("P0001: id must be positive", results["test"].ErrorMessage);
		Assert.True(results["ok"].IsSuccess, results["ok"].ErrorMessage);
	}

	/// <summary>
	/// The failed test gives the line to paste, and with it the test passes, in another database too: the name of a test database is random.
	/// </summary>
	[Fact]
	public async Task Line_of_an_expect_without_an_error_makes_the_test_pass_in_another_database()
	{
		Dictionary<string, (string Act, string ExpectedLine)> tests = new()
		{
			["raised"] = ("call add_order(-1);", "'id must be positive' as message"),
			["quote"] = ("select check_id(-1);", "'id -1 isn''t positive' as message"),
			["do-block"] = ("do $$ begin perform check_id(-1); end $$;", "'id -1 isn''t positive' as message"),
			["cyrillic"] = ("call cyrillic();", "'Имя обязательно' as message"),
			["lines"] = ("call lines();", "'first line' as message"),
			["no-text"] = ("call no_text();", "'P0001' as code"),
			["constraint-not-in-the-text"] = ("call other_text();", "'taken' as message"),
			["check"] = ("insert into users (id, name) values (1, '');", "'ck_users_name' as message"),
			["check-in-do-block"] = ("do $$ begin insert into users (id, name) values (1, ''); end $$;", "'ck_users_name' as message"),
			["domain"] = ("call take_positive(-1);", "'positive_ck' as message"),
			["foreign-key"] = ("insert into users (id, name, customer_id) values (1, 'a', 5);", "'fk_users_customers' as message"),
			["primary-key"] = ("insert into users (id, name) values (1, 'a'), (1, 'b');", "'users_pkey' as message"),
			["unique-constraint"] = ("insert into users (id, name, email) values (1, 'a', 'x'), (2, 'b', 'x');", "'uq_users_email' as message"),
			["unique-index"] = ("insert into users (id, name) values (1, 'a'), (2, 'a');", "'ix_users_name' as message"),
			["not-null"] = ("insert into users (id, name) values (1, null);", "'null value in column \"name\" of relation \"users\" violates not-null constraint' as message"),
			["too-long"] = ("insert into users (id, name) values (1, '12345678901');", "'value too long for type character varying(10)' as message"),
			// the texts of these name the database. pg_monitor is a role of every server, without permissions on the database.
			["create-schema-denied"] = ("set local role pg_monitor; create schema denied;", "'permission denied for database' as message"),
			["temp-table-denied"] = (
				"do $$ begin execute format('revoke temporary on database %I from public', current_database()); end $$; "
				+ "set local role pg_monitor; create temporary table denied (id int);",
				"'permission denied to create temporary tables in database \"' as message"
			),
			["raised-with-database"] = (
				"do $$ begin raise exception 'in % orders are closed', current_database(); end $$;",
				"'orders are closed' as message"
			),
		};

		using TempProject project = CreateProject(tests.ToDictionary(t => t.Key, t => $"select 'error' as expect; {t.Value.Act}"));
		Dictionary<string, TestRunResult> failed = await RunAsync(CreateBuilder(project), tests.Keys);

		Dictionary<string, string> pasted = [];
		foreach ((string name, TestRunResult result) in failed)
		{
			Assert.False(result.IsSuccess, name);
			Assert.StartsWith("The 'expect' result set gives neither 'message' nor 'code', so any error would pass the test.", result.ErrorMessage);

			string line = result.ErrorMessage!.ReplaceLineEndings("\n").Split('\n')[^1];
			Assert.Equal($"select 'error' as expect, {tests[name].ExpectedLine};", line);
			pasted[name] = $"{line} {tests[name].Act}";
		}

		await using DbLiveBuilder otherDatabase = CreateBuilder().SetDbConnection(DbCnnString.SetRandomPostgreSqlDatabaseName());
		IDbLiveDA otherDA = otherDatabase.GetRequiredService<IDbLiveDA>();
		await otherDA.CreateDBAsync();
		try
		{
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
			["wrong-name"] = "call add_ordr(-1);",
			["wrong-name-in-do-block"] = "do $$ begin call add_ordr(-1); end $$;",
			["wrong-schema"] = "call nope.add_order(-1);",
			["wrong-function"] = "select check_idd(-1);",
			["missing-parameter"] = "call add_order();",
			["wrong-parameter"] = "call add_order(idd => -1);",
			["wrong-type"] = "call add_order('abc');",
			["wrong-type-in-do-block"] = "do $$ begin call add_order('abc'); end $$;",
			["too-large"] = "call add_order('99999999999');",
			["wrong-date"] = "call take_date('abc');",
			["date-out-of-range"] = "call take_date('2026-02-30');",
			["wrong-enum"] = "call take_mood('sad');",
			["function-called-as-procedure"] = "call check_id(-1);",
			["wrong-table"] = "insert into userz (id) values (1);",
			["wrong-column"] = "insert into users (idd) values (1);",
			["syntax-error"] = "cal add_order(-1);",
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
}
