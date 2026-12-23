using DbLive.Testing;
using System.Diagnostics.CodeAnalysis;

namespace DbLive.MSSQL.Tests;

/// <summary>
/// Tests that run in parallel in one database can fail only because of each other. <c>RunAllTestsAsync</c> runs a failed test again,
/// alone. The two SQL tests here always deadlock when they run together: each updates its row, waits until the other one has done
/// the same, and updates the row of the other.
/// </summary>
[SuppressMessage("Usage", "xUnit1041:Fixture arguments to test classes must have fixture sources", Justification = "AssemblyFixture will be properly supported in xUnit v3. waiting.")]
public class ParallelTestsRerunTests(SqlServerIntegrationFixture fixture, ITestOutputHelper output)
	: SqlServerDbTests(fixture, output)
{
	// a sequence is not rolled back: 1 and 2 are the runs in parallel, which wait for each other, 3 is the run alone, which does not.
	private static string UpdateBoth(string first, string second) => $"""
		update dbo.{first} set X = 1;

		declare @run int = next value for dbo.Runs;
		while @run <= 2 and (select cast(current_value as int) from sys.sequences where name = 'Runs') < 2
			waitfor delay '00:00:00.050';

		update dbo.{second} set X = 1;
		""";

	// reads no table: a select from A or B after the catch can be the victim of a second deadlock, and the test fails with that one.
	private const string Assertion = """
		select 1 as x;
		select 'rows' as assert;
		select 1 as x;
		""";

	[Theory]
	[InlineData(false, "was deadlocked on lock resources")]
	// the usual error handler: the error of the test is not the deadlock, but the transaction that the deadlock ended.
	[InlineData(true, "The transaction of the test ended before the test did")]
	public async Task Deadlocked_test_passes_when_it_runs_again_alone(bool catchError, string expectedError)
	{
		string Test(string first, string second) => catchError
			? $"""
				begin try
					{UpdateBoth(first, second)}
				end try
				begin catch
					if @@trancount > 0 rollback;
				end catch
				{Assertion}
				"""
			: $"""
				{UpdateBoth(first, second)}
				{Assertion}
				""";

		using TempProject project = new TempProject()
			.AddFile("Migrations/001.migration.sql", """
				create table dbo.A ( X int not null );
				create table dbo.B ( X int not null );
				insert into dbo.A values ( 0 );
				insert into dbo.B values ( 0 );
				create sequence dbo.Runs as int start with 1;
				""")
			.AddFile("Tests/a-then-b.sql", Test("A", "B"))
			.AddFile("Tests/b-then-a.sql", Test("B", "A"));

		List<string> log = [];
		DbLiveBuilder builder = CreateBuilder(project).LogTo(line =>
		{
			log.Add(line);
			Output.WriteLine(line);
		});
		await builder.CreateDeployer().DeployAsync(DeployParameters.Default);

		await builder.CreateTester().RunAllTestsAsync();

		string failed = Assert.Single(log, line => line.Contains("FAILED"));
		Assert.Contains("WRN] FAILED in parallel with other tests, will run again alone: Tests/", failed);
		Assert.Contains(expectedError, failed);
		Assert.Contains(log, line => line.Contains("Passed: 2, Failed: 0."));
	}
}
