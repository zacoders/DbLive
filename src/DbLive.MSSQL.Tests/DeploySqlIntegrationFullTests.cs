using DbLive.Testing;
using System.Reflection;

namespace DbLive.MSSQL.Tests;

public class DeploySqlIntegrationFullTests(SqlServerIntegrationFixture fixture, ITestOutputHelper output)
	: SqlServerDbTests(fixture, output)
{
	[Fact]
	public async Task DeployProject_Full()
	{
		DbLiveBuilder builder = CreateBuilder().SetProject(Assembly.Load("DemoMSSQL"));
		IDbLive deployer = builder.CreateDeployer();
		IDbLiveTester tester = builder.CreateTester();

		await deployer.DeployAsync(DeployParameters.Default);
		await tester.RunAllTestsAsync();
	}
}