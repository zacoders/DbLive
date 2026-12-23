using DbLive.Testing;
using System.Diagnostics.CodeAnalysis;

namespace DbLive.PostgreSQL.Tests;

/// <summary>
/// Tests that run in parallel in one database can fail only because of each other. <c>RunAllTestsAsync</c> runs a failed test again,
/// alone. The two SQL tests here always deadlock when they run together: each updates its row, waits until the other one has done
/// the same, and updates the row of the other.
/// </summary>
[SuppressMessage("Usage", "xUnit1041:Fixture arguments to test classes must have fixture sources", Justification = "AssemblyFixture will be properly supported in xUnit v3. waiting.")]
public class SqlTestsInParallelTests(PostgreSqlFixture fixture, ITestOutputHelper output)
	: PostgreSqlDbTests(fixture, output)
{
	// a sequence is not rolled back: 1 and 2 are the runs in parallel, which wait for each other, 3 is the run alone, which does not.
	private static string Test(string first, string second) => $"""
		update {first} set x = 1;

		do $$
		begin
			if nextval('runs') <= 2 then
				while (select last_value from runs) < 2 loop
					perform pg_sleep(0.05);
				end loop;
			end if;
		end $$;

		update {second} set x = 1;

		select 1 as x;
		select 'rows' as assert;
		select 1 as x;
		""";

	[Fact]
	public async Task Deadlocked_test_passes_when_it_runs_again_alone()
	{
		using TempProject project = new TempProject()
			.AddFile("settings.json", """{ "NumberOfThreadsForTestsRun": 10 }""")
			.AddFile("Migrations/001.migration.sql", """
				create table a ( x int not null );
				create table b ( x int not null );
				insert into a values ( 0 );
				insert into b values ( 0 );
				create sequence runs;
				""")
			.AddFile("Tests/a-then-b.sql", Test("a", "b"))
			.AddFile("Tests/b-then-a.sql", Test("b", "a"));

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
		Assert.Contains("40P01: deadlock detected", failed);
		Assert.Contains(log, line => line.Contains("Passed: 2, Failed: 0."));
	}
}
