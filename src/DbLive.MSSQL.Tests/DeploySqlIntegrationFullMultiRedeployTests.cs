using DbLive.Testing;
using System.Reflection;

namespace DbLive.MSSQL.Tests;


public class DeploySqlIntegrationFullMultiRedeployTests(SqlServerIntegrationFixture fixture, ITestOutputHelper output)
	: SqlServerDbTests(fixture, output)
{
	[Fact]
	public async Task DeployProject_Full_Plus_Breaking()
	{
		DbLiveBuilder builder = CreateBuilder().SetProject(Assembly.Load("DemoMSSQL"));
		IDbLive deployer = builder.CreateDeployer();
		IDbLiveTester tester = builder.CreateTester();

		await deployer.DeployAsync(DeployParameters.Default);
		await tester.RunAllTestsAsync();

		await deployer.DeployAsync(DeployParameters.Breaking);

		// Redeploy again

		await deployer.DeployAsync(DeployParameters.Default);
		await tester.RunAllTestsAsync();

		await deployer.DeployAsync(DeployParameters.Breaking);
	}
}