using DbLive.Adapter;
using DbLive.Schema;
using DbLive.Testing;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute.ExceptionExtensions;
using System.Reflection;

namespace DbLive.xunit.v3.Tests;

/// <summary>
/// <c>DeploymentTest</c> calls <c>DbLiveDeploymentTest.RunAsync</c> of the core, which <c>DbLive.Tests</c> tests in full:
/// these tests check that it passes the fixture builder, the output and the drop flag.
/// </summary>
public class DeploymentTestTests
{
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task DeployAsync_deploys_three_times_drops_the_database_when_asked_and_disposes_the_builder(bool dropDatabaseOnComplete)
	{
		IDbLive dbLive = Substitute.For<IDbLive>();
		IDbLiveDA da = Substitute.For<IDbLiveDA>();
		da.GetSchemaSnapshotAsync().Returns(_ => new SchemaSnapshot([]));
		FixtureBuilder fixtureBuilder = new(dbLive, da);
		DeploymentTest test = new(fixtureBuilder, dropDatabaseOnComplete);

		await test.DeployAsync(Substitute.For<ITestOutputHelper>());

		await dbLive.Received(3).DeployAsync(Arg.Any<DeployParameters>());
		await da.Received(dropDatabaseOnComplete ? 1 : 0).DropDbAsync();
		Assert.Throws<ObjectDisposedException>(() => fixtureBuilder.Builder!.CreateDeployer());
	}

	[Fact]
	public async Task Failed_deployment_writes_the_error_of_the_drop_to_the_output_and_throws_its_own_error()
	{
		IDbLive dbLive = Substitute.For<IDbLive>();
		dbLive.DeployAsync(Arg.Any<DeployParameters>()).ThrowsAsync(new InvalidOperationException("deployment failed"));
		IDbLiveDA da = Substitute.For<IDbLiveDA>();
		da.DropDbAsync().ThrowsAsync(new TimeoutException("drop failed"));
		ITestOutputHelper output = Substitute.For<ITestOutputHelper>();
		DeploymentTest test = new(new FixtureBuilder(dbLive, da), dropDatabaseOnComplete: true);

		InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(() => test.DeployAsync(output));

		Assert.Equal("deployment failed", ex.Message);
		output.Received(1).WriteLine(Arg.Is<string>(line =>
			line.StartsWith("The database was not dropped after the failed deployment: System.TimeoutException: drop failed")));
	}

	[Fact]
	public async Task DeployAsync_NullOutput_Throws()
	{
		DeploymentTest test = new(new FixtureBuilder(Substitute.For<IDbLive>(), Substitute.For<IDbLiveDA>()), dropDatabaseOnComplete: false);

		_ = await Assert.ThrowsAsync<ArgumentNullException>(() => test.DeployAsync(null!));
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
