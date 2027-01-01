using DbLive.Testing;
using DbLive.xunit.SqlTest;
using System.Reflection;
using Xunit.Sdk;
using Xunit.v3;

namespace DbLive.xunit.v3.Tests;

public class SqlFactDiscovererTests
{
	[Fact]
	public async Task Discover_WithoutProjectDirMetadata_FindsTests_GoToSourceOpensTheTestMethod()
	{
		IXunitTestCase testCase = Assert.Single(await DiscoverAsync<EmbeddedScriptsHost>());

		Assert.Equal("Tests/example.sql", testCase.TestCaseDisplayName);
		Assert.Equal(["Tests/example.sql"], Assert.IsType<XunitTestCase>(testCase).TestMethodArguments);
		SqlFactAttribute sqlFact = GetSqlFact<EmbeddedScriptsHost>();
		Assert.EndsWith(nameof(SqlFactDiscovererTests) + ".cs", testCase.SourceFilePath);
		Assert.Equal(sqlFact.SourceFilePath, testCase.SourceFilePath);
		Assert.Equal(sqlFact.SourceLineNumber, testCase.SourceLineNumber);
	}

	[Fact]
	public async Task Discover_WithProjectDirMetadata_GoToSourceOpensTheScriptInTheSourceProject()
	{
		IXunitTestCase testCase = Assert.Single(await DiscoverAsync<ProjectDirHost>());

		Assert.Equal("Tests/no_user_tables.sql", testCase.TestCaseDisplayName);

		string expectedPath = DbLiveSqlTests.Get(Assembly.Load("DemoMSSQLEmpty")).Single().SourceFilePath!;
		Assert.Equal(expectedPath, testCase.SourceFilePath);
		Assert.Equal(1, testCase.SourceLineNumber);
		Assert.True(File.Exists(testCase.SourceFilePath));
	}

	[Fact]
	public async Task Discover_FixtureOfABaseClass_FindsTests()
	{
		IXunitTestCase testCase = Assert.Single(await DiscoverAsync<DerivedHost>());

		Assert.Equal("Tests/example.sql", testCase.TestCaseDisplayName);
	}

	[Fact]
	public async Task Discover_EveryTestCaseHasItsOwnUniqueID_StableBetweenRuns()
	{
		IReadOnlyCollection<IXunitTestCase> first = await DiscoverAsync<DemoHost>();
		IReadOnlyCollection<IXunitTestCase> second = await DiscoverAsync<DemoHost>();

		Assert.True(first.Count > 1);
		Assert.Equal(first.Count, first.Select(t => t.UniqueID).Distinct().Count());
		Assert.Equal(first.Select(t => t.UniqueID), second.Select(t => t.UniqueID));
	}

	[Fact]
	public async Task Discover_TraitsOfTheMethod_AreOnEveryTestCase()
	{
		IXunitTestCase testCase = Assert.Single(await DiscoverAsync<TraitHost>());

		Assert.Equal(["SQL"], testCase.Traits["Category"]);
	}

	[Fact]
	public async Task Discover_ProjectError_Throws()
	{
		// not caught: xUnit turns an exception of a discoverer into a failing test, "Exception during discovery".
		ScriptsNotEmbeddedException ex = await Assert.ThrowsAsync<ScriptsNotEmbeddedException>(() => DiscoverAsync<WithoutScriptsHost>());

		Assert.Equal("DbLive", ex.AssemblyName);
	}

	[Theory]
	[InlineData(typeof(NoFixtureHost), "the test class DbLive.xunit.v3.Tests.SqlFactDiscovererTests+NoFixtureHost has no IClassFixture<T> where T derives from DbLiveTestFixture")]
	[InlineData(typeof(OtherFixtureHost), "the test class DbLive.xunit.v3.Tests.SqlFactDiscovererTests+OtherFixtureHost has no IClassFixture<T> where T derives from DbLiveTestFixture")]
	[InlineData(typeof(TwoFixturesHost), "the test class DbLive.xunit.v3.Tests.SqlFactDiscovererTests+TwoFixturesHost has more than one IClassFixture<T> where T derives from DbLiveTestFixture: ")]
	[InlineData(typeof(AbstractFixtureHost), "the fixture DbLive.xunit.v3.Tests.SqlFactDiscovererTests+AbstractFixture is abstract")]
	[InlineData(typeof(BaseFixtureHost), "the fixture DbLive.xunit.DbLiveTestFixture has no public parameterless constructor")]
	[InlineData(typeof(ParameterFixtureHost), "the fixture DbLive.xunit.v3.Tests.SqlFactDiscovererTests+ParameterFixture has no public parameterless constructor")]
	[InlineData(typeof(InternalConstructorFixtureHost), "the fixture DbLive.xunit.v3.Tests.SqlFactDiscovererTests+InternalConstructorFixture has no public parameterless constructor")]
	public async Task Discover_InvalidFixture_FailingTestCaseExplainsTheFix(Type host, string problem)
	{
		IXunitTestCase testCase = Assert.Single(await DiscoverAsync(host));

		ExecutionErrorTestCase error = Assert.IsType<ExecutionErrorTestCase>(testCase);
		Assert.StartsWith($"Invalid fixture for SqlFact: {problem}", error.ErrorMessage);
		Assert.Contains(
			"""
			public class MyTestFixture()
				: DbLiveTestFixture(new MsSqlContainerFixtureBuilder(typeof(MyDbMarker).Assembly), dropDatabaseOnComplete: true);
			""",
			error.ErrorMessage
		);
		Assert.Equal($"{host.FullName}.{nameof(EmbeddedScriptsHost.SqlAsync)}", error.TestCaseDisplayName);
		Assert.Equal(GetSqlFact(host).SourceFilePath, error.SourceFilePath);
	}

	[Fact]
	public async Task Discovered_test_case_survives_serialization()
	{
		// Visual Studio serializes the test cases between discovery and run.
		IXunitTestCase testCase = Assert.Single(await DiscoverAsync<ProjectDirHost>());

		IXunitTestCase copy = Assert.IsAssignableFrom<IXunitTestCase>(
			SerializationHelper.Instance.Deserialize(SerializationHelper.Instance.Serialize(testCase))
		);

		Assert.Equal(testCase.TestCaseDisplayName, copy.TestCaseDisplayName);
		Assert.Equal(testCase.UniqueID, copy.UniqueID);
		Assert.Equal(Assert.IsType<XunitTestCase>(testCase).TestMethodArguments, Assert.IsType<XunitTestCase>(copy).TestMethodArguments);
		Assert.Equal(testCase.SourceFilePath, copy.SourceFilePath);
		Assert.Equal(testCase.SourceLineNumber, copy.SourceLineNumber);
	}

	private static Task<IReadOnlyCollection<IXunitTestCase>> DiscoverAsync<THost>() => DiscoverAsync(typeof(THost));

	private static async Task<IReadOnlyCollection<IXunitTestCase>> DiscoverAsync(Type host)
	{
		MethodInfo method = host.GetMethod(nameof(EmbeddedScriptsHost.SqlAsync))!;
		XunitTestAssembly testAssembly = new(host.Assembly, configFilePath: null);
		XunitTestCollection testCollection = new(testAssembly, collectionDefinition: null, disableParallelization: false, displayName: "SQL tests", uniqueID: null);
		XunitTestClass testClass = new(host, testCollection, uniqueID: null);
		XunitTestMethod testMethod = new(testClass, method, testMethodArguments: [], uniqueID: null);

		return await new SqlFactDiscoverer().Discover(Substitute.For<ITestFrameworkDiscoveryOptions>(), testMethod, GetSqlFact(host));
	}

	private static SqlFactAttribute GetSqlFact<THost>() => GetSqlFact(typeof(THost));

	private static SqlFactAttribute GetSqlFact(Type host) => host.GetMethod(nameof(EmbeddedScriptsHost.SqlAsync))!.GetCustomAttribute<SqlFactAttribute>()!;

	// The hosts are abstract, so xUnit does not run their SQL tests as tests of this assembly.

	public abstract class EmbeddedScriptsHost : IClassFixture<EmbeddedScriptsFixture>
	{
		[SqlFact]
		public Task SqlAsync(string testFileRelativePath) => Task.CompletedTask;
	}

	public abstract class ProjectDirHost : IClassFixture<ProjectDirFixture>
	{
		[SqlFact]
		public Task SqlAsync(string testFileRelativePath) => Task.CompletedTask;
	}

	public abstract class DemoHost : IClassFixture<DemoFixture>
	{
		[SqlFact]
		public Task SqlAsync(string testFileRelativePath) => Task.CompletedTask;
	}

	public abstract class DerivedHost : EmbeddedScriptsHost
	{
	}

	public abstract class TraitHost : IClassFixture<EmbeddedScriptsFixture>
	{
		[SqlFact]
		[Trait("Category", "SQL")]
		public Task SqlAsync(string testFileRelativePath) => Task.CompletedTask;
	}

	public abstract class WithoutScriptsHost : IClassFixture<WithoutScriptsFixture>
	{
		[SqlFact]
		public Task SqlAsync(string testFileRelativePath) => Task.CompletedTask;
	}

	public abstract class NoFixtureHost
	{
		[SqlFact]
		public Task SqlAsync(string testFileRelativePath) => Task.CompletedTask;
	}

	public abstract class OtherFixtureHost : IClassFixture<OtherFixture>
	{
		[SqlFact]
		public Task SqlAsync(string testFileRelativePath) => Task.CompletedTask;
	}

	public abstract class TwoFixturesHost : IClassFixture<EmbeddedScriptsFixture>, IClassFixture<ProjectDirFixture>
	{
		[SqlFact]
		public Task SqlAsync(string testFileRelativePath) => Task.CompletedTask;
	}

	// xUnit1056 (the fixture must have a single public non-static constructor) flags an abstract fixture and one with an internal
	// constructor when the user compiles the test class; the discoverer explains them too.
#pragma warning disable xUnit1056
	public abstract class AbstractFixtureHost : IClassFixture<AbstractFixture>
	{
		[SqlFact]
		public Task SqlAsync(string testFileRelativePath) => Task.CompletedTask;
	}

	public abstract class BaseFixtureHost : IClassFixture<DbLiveTestFixture>
	{
		[SqlFact]
		public Task SqlAsync(string testFileRelativePath) => Task.CompletedTask;
	}

	public abstract class ParameterFixtureHost : IClassFixture<ParameterFixture>
	{
		[SqlFact]
		public Task SqlAsync(string testFileRelativePath) => Task.CompletedTask;
	}

	public abstract class InternalConstructorFixtureHost : IClassFixture<InternalConstructorFixture>
	{
		[SqlFact]
		public Task SqlAsync(string testFileRelativePath) => Task.CompletedTask;
	}
#pragma warning restore xUnit1056

	public class EmbeddedScriptsFixture() : DbLiveTestFixture(new FixtureBuilder(typeof(EmbeddedScriptsFixture).Assembly), dropDatabaseOnComplete: false);

	public class ProjectDirFixture() : DbLiveTestFixture(new FixtureBuilder(Assembly.Load("DemoMSSQLEmpty")), dropDatabaseOnComplete: false);

	public class DemoFixture() : DbLiveTestFixture(new FixtureBuilder(Assembly.Load("DemoMSSQL")), dropDatabaseOnComplete: false);

	public class WithoutScriptsFixture() : DbLiveTestFixture(new FixtureBuilder(typeof(DbLiveBuilder).Assembly), dropDatabaseOnComplete: false);

	public class OtherFixture;

	public abstract class AbstractFixture() : DbLiveTestFixture(new FixtureBuilder(typeof(AbstractFixture).Assembly), dropDatabaseOnComplete: false);

	public class ParameterFixture(Assembly projectAssembly) : DbLiveTestFixture(new FixtureBuilder(projectAssembly), dropDatabaseOnComplete: false);

	public class InternalConstructorFixture : DbLiveTestFixture
	{
		internal InternalConstructorFixture() : base(new FixtureBuilder(typeof(InternalConstructorFixture).Assembly), dropDatabaseOnComplete: false)
		{
		}
	}

	/// <param name="projectAssembly">This assembly, which has no ProjectDir metadata, a demo with it, or an assembly without scripts.</param>
	private sealed class FixtureBuilder(Assembly projectAssembly) : IDbLiveFixtureBuilder
	{
		public Task<DbLiveBuilder> GetBuilderAsync() => throw new NotSupportedException("Only discovery is tested.");

		public Assembly GetProjectAssembly() => projectAssembly;
	}
}
