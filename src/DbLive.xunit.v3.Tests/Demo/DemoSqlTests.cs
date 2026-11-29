using DbLive.MSSQL;
using DbLive.Testing;
using System.Reflection;

namespace DbLive.xunit.v3.Tests.Demo;

public class DemoMsSqlFixture()
	: DbLiveTestFixture(
		fixtureBuilder: new MsSqlContainerFixtureBuilder(Assembly.Load("DemoMSSQL")),
		dropDatabaseOnComplete: true
	  );

/// <summary>
/// The SQL tests of DemoMSSQL on SQL Server in Docker, one test case per file, as a user of DbLive.xunit.v3 writes them.
/// </summary>
public class DemoSqlTests(ITestOutputHelper output, DemoMsSqlFixture fixture)
	: IClassFixture<DemoMsSqlFixture>
{
	[SqlFact]
	public async Task SqlAsync(string testFileRelativePath)
	{
		TestRunResult result = await fixture.Tester.RunTestAsync(output.WriteLine, testFileRelativePath);
		Assert.True(result.IsSuccess, result.ErrorMessage);
	}
}
