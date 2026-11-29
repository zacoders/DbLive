using DbLive.MSSQL;
using System.Reflection;

namespace DbLive.xunit.v3.Tests.Demo;

public class DemoDeploymentTests(ITestOutputHelper output)
{
	/// <summary>
	/// Deploys DemoMSSQL to an empty database on SQL Server in Docker as production does, in three deployments, then drops
	/// the database. The log of DbLive is in the output of the test.
	/// </summary>
	[SqlDeployFact]
	public async Task ReleaseDeploysAsync()
	{
		await new DeploymentTest(
			fixtureBuilder: new MsSqlContainerFixtureBuilder(Assembly.Load("DemoMSSQL")),
			dropDatabaseOnComplete: true
		).DeployAsync(output);

		Assert.Contains(" INF] ", output.Output);
	}
}
