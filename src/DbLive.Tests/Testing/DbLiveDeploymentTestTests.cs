using Microsoft.Extensions.DependencyInjection;
using NSubstitute.ExceptionExtensions;
using System.Reflection;

namespace DbLive.Tests.Testing;

/// <summary>
/// The deployment test on substitutes: the order of the deployments and the SQL tests, the schema check, the drop, the log. On a
/// database server: <c>SchemaCheckTests</c> and <c>TestDatabaseTests</c> of both providers.
/// </summary>
public class DbLiveDeploymentTestTests
{
	[Fact]
	public async Task Deploys_as_production_release_then_breaking_twice()
	{
		IDbLive dbLive = Substitute.For<IDbLive>();
		IDbLiveDA da = Substitute.For<IDbLiveDA>();
		IDbLiveTester tester = Substitute.For<IDbLiveTester>();
		da.GetSchemaSnapshotAsync().Returns(_ => new SchemaSnapshot([]));

		await DbLiveDeploymentTest.RunAsync(new FixtureBuilder(dbLive, da, tester), _ => { }, dropDatabaseOnComplete: false);

		Received.InOrder(() =>
		{
			// the release, without breaking changes, then the SQL tests.
			dbLive.DeployAsync(Arg.Is<DeployParameters>(p =>
				p.CreateDbIfNotExists && p.DeployMigrations && p.DeployCode && !p.DeployBreaking));
			tester.RunAllTestsAsync();

			// the breaking phase as a run of its own, with the SQL tests after it.
			dbLive.DeployAsync(DeployParameters.Breaking);
			tester.RunAllTestsAsync();

			// the second breaking run must not change the schema.
			da.GetSchemaSnapshotAsync();
			dbLive.DeployAsync(DeployParameters.Breaking);
			da.GetSchemaSnapshotAsync();
		});
		await dbLive.Received(3).DeployAsync(Arg.Any<DeployParameters>());
		await tester.Received(2).RunAllTestsAsync();
	}

	[Fact]
	public async Task Second_breaking_deployment_that_changes_the_schema_fails()
	{
		IDbLive dbLive = Substitute.For<IDbLive>();
		IDbLiveDA da = Substitute.For<IDbLiveDA>();
		SchemaObject phone = new(SchemaObjectType.Column, "dbo.Person.Phone", "varchar(20) null", "dbo.Person");
		da.GetSchemaSnapshotAsync().Returns(new SchemaSnapshot([phone]), new SchemaSnapshot([]));

		SchemaChangedException ex = await Assert.ThrowsAsync<SchemaChangedException>(
			() => DbLiveDeploymentTest.RunAsync(new FixtureBuilder(dbLive, da), _ => { }, dropDatabaseOnComplete: false)
		);

		Assert.StartsWith("Deployment test: a second breaking deployment changed the schema.", ex.Message);
		Assert.EndsWith("  missing column dbo.Person.Phone: varchar(20) null", ex.Message);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task RunAsync_drops_the_database_when_asked_and_disposes_the_builder(bool dropDatabaseOnComplete)
	{
		IDbLiveDA da = Substitute.For<IDbLiveDA>();
		da.GetSchemaSnapshotAsync().Returns(_ => new SchemaSnapshot([]));
		FixtureBuilder fixtureBuilder = new(Substitute.For<IDbLive>(), da);

		await DbLiveDeploymentTest.RunAsync(fixtureBuilder, _ => { }, dropDatabaseOnComplete);

		await da.Received(dropDatabaseOnComplete ? 1 : 0).DropDbAsync();
		Assert.Throws<ObjectDisposedException>(() => fixtureBuilder.Builder!.CreateDeployer());
	}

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
		await da.Received(1).DropDbAsync();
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

	private sealed class FixtureBuilder(IDbLive dbLive, IDbLiveDA da, IDbLiveTester? tester = null) : IDbLiveFixtureBuilder
	{
		public DbLiveBuilder? Builder { get; private set; }

		public Task<DbLiveBuilder> GetBuilderAsync()
		{
			Builder = new DbLiveBuilder().ConfigureServices(services => services
				.AddSingleton(dbLive)
				.AddSingleton(da)
				.AddSingleton(tester ?? Substitute.For<IDbLiveTester>()));
			return Task.FromResult(Builder);
		}

		public Assembly GetProjectAssembly() => typeof(FixtureBuilder).Assembly;
	}
}
