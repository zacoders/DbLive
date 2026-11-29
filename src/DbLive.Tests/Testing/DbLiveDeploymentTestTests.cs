using Microsoft.Extensions.DependencyInjection;
using NSubstitute.ExceptionExtensions;
using System.Reflection;

namespace DbLive.Tests.Testing;

/// <summary>
/// What the core adds to the deployment test: the log and the error of the drop go to a delegate. The deployments, the schema check
/// and the drop are tested through <c>DeploymentTest</c> of DbLive.xunit, which calls the core (<c>DeploymentTestTests</c>), and on
/// both providers (<c>SchemaCheckTests</c>, <c>TestDatabaseTests</c>).
/// </summary>
public class DbLiveDeploymentTestTests
{
	[Fact]
	public async Task RunAsync_TheLogOfDbLiveGoesToWriteLine()
	{
		List<string> lines = [];
		IDbLive dbLive = Substitute.For<IDbLive>();
		IDbLiveDA da = Substitute.For<IDbLiveDA>();
		da.GetSchemaSnapshotAsync().Returns(_ => new SchemaSnapshot([]));
		FixtureBuilder fixtureBuilder = new(dbLive, da);
		// the deployer logs to the logger of the builder, as the real one does.
		dbLive.DeployAsync(Arg.Any<DeployParameters>()).Returns(_ =>
		{
			fixtureBuilder.Builder!.GetRequiredService<Serilog.ILogger>().Information("Deployed {Project}", "MyDb");
			return Task.CompletedTask;
		});

		await DbLiveDeploymentTest.RunAsync(fixtureBuilder, lines.Add, dropDatabaseOnComplete: false);

		Assert.Equal(3, lines.Count);
		Assert.All(lines, line => Assert.Matches(@"^\[\d\d:\d\d:\d\d INF\] Deployed MyDb$", line));
	}

	[Fact]
	public async Task FailedDeployment_TheErrorOfTheDropGoesToWriteLine_AndTheErrorOfTheDeploymentIsThrown()
	{
		List<string> lines = [];
		IDbLive dbLive = Substitute.For<IDbLive>();
		dbLive.DeployAsync(Arg.Any<DeployParameters>()).ThrowsAsync(new InvalidOperationException("deployment failed"));
		IDbLiveDA da = Substitute.For<IDbLiveDA>();
		da.DropDbAsync().ThrowsAsync(new TimeoutException("drop failed"));
		FixtureBuilder fixtureBuilder = new(dbLive, da);

		InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
			() => DbLiveDeploymentTest.RunAsync(fixtureBuilder, lines.Add, dropDatabaseOnComplete: true)
		);

		Assert.Equal("deployment failed", ex.Message);
		string line = Assert.Single(lines);
		Assert.StartsWith("The database was not dropped after the failed deployment: System.TimeoutException: drop failed", line);
		Assert.Throws<ObjectDisposedException>(() => fixtureBuilder.Builder!.CreateDeployer());
	}

	[Fact]
	public async Task RunAsync_Null_Throws()
	{
		FixtureBuilder fixtureBuilder = new(Substitute.For<IDbLive>(), Substitute.For<IDbLiveDA>());

		_ = await Assert.ThrowsAsync<ArgumentNullException>(() => DbLiveDeploymentTest.RunAsync(null!, _ => { }, dropDatabaseOnComplete: true));
		_ = await Assert.ThrowsAsync<ArgumentNullException>(() => DbLiveDeploymentTest.RunAsync(fixtureBuilder, null!, dropDatabaseOnComplete: true));
		Assert.Null(fixtureBuilder.Builder);
	}

	private sealed class FixtureBuilder(IDbLive dbLive, IDbLiveDA da) : IDbLiveFixtureBuilder
	{
		public DbLiveBuilder? Builder { get; private set; }

		public Task<DbLiveBuilder> GetBuilderAsync()
		{
			Builder = new DbLiveBuilder().ConfigureServices(services => services
				.AddSingleton(dbLive)
				.AddSingleton(da)
				.AddSingleton(Substitute.For<IDbLiveTester>()));
			return Task.FromResult(Builder);
		}

		public Assembly GetProjectAssembly() => typeof(FixtureBuilder).Assembly;
	}
}
