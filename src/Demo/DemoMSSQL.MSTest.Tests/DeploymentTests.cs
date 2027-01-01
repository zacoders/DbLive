using DbLive.MSSQL;
using DbLive.Testing;
using System.Reflection;

namespace DemoMSSQL.MSTest.Tests;

[TestClass]
public class DeploymentTests
{
	public TestContext TestContext { get; set; } = null!;

	/// <summary>
	/// Deploys the project to an empty database as production does, in three deployments:
	/// 1. migrations and code, then the SQL tests;
	/// 2. the breaking phase, then the SQL tests again;
	/// 3. the breaking phase once more, which must not change the schema.
	/// Then drops the database.
	/// </summary>
	[TestMethod]
	public Task ReleaseDeploys() => DbLiveDeploymentTest.RunAsync(
		new MsSqlContainerFixtureBuilder(Assembly.Load("DemoMSSQL")),
		TestContext.WriteLine,
		dropDatabaseOnComplete: true);
}
