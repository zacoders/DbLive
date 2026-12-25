using DbLive.MSSQL;
using DbLive.Testing;
using System.Reflection;

namespace DemoMSSQL.MSTest.Tests;

/// <summary>
/// Every SQL test file of DemoMSSQL is a test case of its own, named after its path.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class SqlTestFilesAttribute : Attribute, ITestDataSource
{
	public IEnumerable<object?[]> GetData(MethodInfo methodInfo)
		=> DbLiveSqlTests.Get(Assembly.Load("DemoMSSQL")).Select(test => new object?[] { test.RelativePath });

	public string? GetDisplayName(MethodInfo methodInfo, object?[]? data) => (string?)data?[0];
}

[TestClass]
public class SqlTests
{
	private static DbLiveTestDatabase? _database;

	public TestContext TestContext { get; set; } = null!;

	[ClassInitialize]
	public static async Task DeployAsync(TestContext _)
		=> _database = await DbLiveTestDatabase.DeployAsync(
			new MsSqlContainerFixtureBuilder(Assembly.Load("DemoMSSQL")),
			dropDatabaseOnDispose: true);

	[ClassCleanup]
	public static async Task DropAsync()
	{
		// null when the deployment failed: MSTest runs the cleanup then too.
		if (_database is not null)
		{
			await _database.DisposeAsync();
		}
	}

	[TestMethod]
	[SqlTestFiles]
	public async Task Sql(string testFileRelativePath)
	{
		TestRunResult result = await _database!.Tester.RunTestAsync(TestContext.WriteLine, testFileRelativePath);
		Assert.IsTrue(result.IsSuccess, result.ErrorMessage);
	}
}
