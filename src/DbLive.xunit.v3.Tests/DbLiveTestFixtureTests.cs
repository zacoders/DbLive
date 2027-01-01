using DbLive.Adapter;
using DbLive.Testing;
using Microsoft.Extensions.DependencyInjection;
using System.Reflection;

namespace DbLive.xunit.v3.Tests;

public class DbLiveTestFixtureTests
{
	[Fact]
	public async Task Tester_is_the_tester_of_the_builder_after_InitializeAsync_and_throws_before()
	{
		IDbLiveTester tester = Substitute.For<IDbLiveTester>();
		DbLiveTestFixture fixture = new(new FixtureBuilder(Substitute.For<IDbLiveDA>(), tester), dropDatabaseOnComplete: false);

		InvalidOperationException ex = Assert.Throws<InvalidOperationException>(() => fixture.Tester);
		Assert.StartsWith("The fixture is not initialized", ex.Message);

		await fixture.InitializeAsync();

		await fixture.Tester.RunAllTestsAsync();
		await tester.Received(1).RunAllTestsAsync();
		await fixture.DisposeAsync();
	}

	[Fact]
	public async Task ConnectionString_is_the_string_of_the_builder_after_InitializeAsync_and_throws_before()
	{
		DbLiveTestFixture fixture = new(new FixtureBuilder(Substitute.For<IDbLiveDA>()), dropDatabaseOnComplete: false);

		InvalidOperationException ex = Assert.Throws<InvalidOperationException>(() => fixture.ConnectionString);
		Assert.StartsWith("The fixture is not initialized", ex.Message);

		await fixture.InitializeAsync();

		Assert.Equal(FixtureBuilder.ConnectionString, fixture.ConnectionString);
		await fixture.DisposeAsync();
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task DisposeAsync_DropsTheDatabase_WhenAsked_AndDisposesTheBuilder(bool dropDatabaseOnComplete)
	{
		IDbLiveDA da = Substitute.For<IDbLiveDA>();
		FixtureBuilder fixtureBuilder = new(da);
		DbLiveTestFixture fixture = new(fixtureBuilder, dropDatabaseOnComplete);
		await fixture.InitializeAsync();

		await fixture.DisposeAsync();

		await da.Received(dropDatabaseOnComplete ? 1 : 0).DropDbAsync();
		Assert.Throws<ObjectDisposedException>(() => fixtureBuilder.Builder!.CreateTester());
	}

	[Fact]
	public async Task DisposeAsync_WithoutInitializeAsync_DoesNothing()
	{
		// xUnit disposes a fixture whose InitializeAsync failed; discovery creates one and never initializes it.
		FixtureBuilder fixtureBuilder = new(Substitute.For<IDbLiveDA>());
		DbLiveTestFixture fixture = new(fixtureBuilder, dropDatabaseOnComplete: true);

		await fixture.DisposeAsync();

		Assert.Null(fixtureBuilder.Builder);
	}

	private sealed class FixtureBuilder(IDbLiveDA da, IDbLiveTester? tester = null) : IDbLiveFixtureBuilder
	{
		public const string ConnectionString = "Server=test;Database=DbLive--1;User Id=sa;Password=secret";

		public DbLiveBuilder? Builder { get; private set; }

		public Task<DbLiveBuilder> GetBuilderAsync()
		{
			Builder = new DbLiveBuilder().SetDbConnection(ConnectionString).ConfigureServices(services => services
				.AddSingleton(Substitute.For<IDbLive>())
				.AddSingleton(da)
				.AddSingleton(tester ?? Substitute.For<IDbLiveTester>()));
			return Task.FromResult(Builder);
		}

		public Assembly GetProjectAssembly() => typeof(FixtureBuilder).Assembly;
	}
}
