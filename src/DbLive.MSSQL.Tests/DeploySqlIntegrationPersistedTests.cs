using DbLive.Testing;
using System.Reflection;

namespace DbLive.MSSQL.Tests;


public class DeploySqlIntegrationPersistedTests(SqlServerIntegrationFixture fixture, ITestOutputHelper output)
	: SqlServerDbTests(fixture, output, dbName: "DbLive-PersistedTest", keepDb: true)
{
	[Fact]
	public async Task DeployProject_PersistedDbName()
	{
		DbLiveBuilder builder = CreateBuilder().SetProject(Assembly.Load("DemoMSSQL"));
		IDbLive deployer = builder.CreateDeployer();
		IDbLiveTester tester = builder.CreateTester();

		await deployer.DeployAsync(DeployParameters.Default);
		await tester.RunAllTestsAsync();
		await deployer.DeployAsync(DeployParameters.Breaking);
	}
}