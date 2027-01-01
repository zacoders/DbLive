using DbLive.Testing;
using System.Reflection;

namespace DbLive.MSSQL.Tests;

public class DeploySqlIntegrationFullRepeatTests(SqlServerIntegrationFixture fixture, ITestOutputHelper output)
	: SqlServerDbTests(fixture, output)
{
	[Fact]
	public async Task DeployProject_Full_And_Repeat()
	{
		DbLiveBuilder builder = CreateBuilder().SetProject(Assembly.Load("DemoMSSQL"));
		IDbLive deployer = builder.CreateDeployer();
		IDbLiveTester tester = builder.CreateTester();

		await deployer.DeployAsync(DeployParameters.Default);
		await tester.RunAllTestsAsync();

		//repeat, so code should be deployed again
		await deployer.DeployAsync(DeployParameters.Default);
		await tester.RunAllTestsAsync();
	}
}