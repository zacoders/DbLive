using Microsoft.Extensions.DependencyInjection;
using NSubstitute.ExceptionExtensions;
using System.Reflection;

namespace DbLive.Tests.Testing;

public class DbLiveTestDatabaseTests
{
	[Fact]
	public async Task DeployAsync_DeploysMigrationsCodeAndBreaking_IntoANewDatabase_WithoutTheTests()
	{
		IDbLive dbLive = Substitute.For<IDbLive>();
		IDbLiveTester tester = Substitute.For<IDbLiveTester>();

		await using DbLiveTestDatabase database = await DbLiveTestDatabase.DeployAsync(
			new FixtureBuilder(dbLive, Substitute.For<IDbLiveDA>(), tester),
			dropDatabaseOnDispose: false
		);

		await dbLive.Received(1).DeployAsync(Arg.Is<DeployParameters>(p =>
			p.CreateDbIfNotExists && p.DeployMigrations && p.DeployCode && p.DeployBreaking && !p.RepairMigrationChecksums));
		await tester.DidNotReceive().RunAllTestsAsync();

		await database.Tester.RunAllTestsAsync();

		await tester.Received(1).RunAllTestsAsync();
	}

	[Fact]
	public async Task ConnectionString_IsTheStringOfTheBuilder_AlsoAfterDispose()
	{
		DbLiveTestDatabase database = await DbLiveTestDatabase.DeployAsync(
			new FixtureBuilder(Substitute.For<IDbLive>(), Substitute.For<IDbLiveDA>()),
			dropDatabaseOnDispose: true
		);

		Assert.Equal(FixtureBuilder.ConnectionString, database.ConnectionString);

		await database.DisposeAsync();

		Assert.Equal(FixtureBuilder.ConnectionString, database.ConnectionString);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task DisposeAsync_DropsTheDatabaseWhenAsked_AndDisposesTheBuilder(bool dropDatabaseOnDispose)
	{
		IDbLiveDA da = Substitute.For<IDbLiveDA>();
		FixtureBuilder fixtureBuilder = new(Substitute.For<IDbLive>(), da);
		DbLiveTestDatabase database = await DbLiveTestDatabase.DeployAsync(fixtureBuilder, dropDatabaseOnDispose);

		await database.DisposeAsync();

		await da.Received(dropDatabaseOnDispose ? 1 : 0).DropDbAsync();
		Assert.Throws<ObjectDisposedException>(() => fixtureBuilder.Builder!.CreateTester());
	}

	[Fact]
	public async Task DisposeAsync_Twice_DropsOnce()
	{
		IDbLiveDA da = Substitute.For<IDbLiveDA>();
		DbLiveTestDatabase database = await DbLiveTestDatabase.DeployAsync(new FixtureBuilder(Substitute.For<IDbLive>(), da), dropDatabaseOnDispose: true);

		await database.DisposeAsync();
		await database.DisposeAsync();

		await da.Received(1).DropDbAsync();
	}

	[Fact]
	public async Task DisposeAsync_DropFails_ThrowsItsError_AndDisposesTheBuilder()
	{
		IDbLiveDA da = Substitute.For<IDbLiveDA>();
		da.DropDbAsync().ThrowsAsync(new InvalidOperationException("drop failed"));
		FixtureBuilder fixtureBuilder = new(Substitute.For<IDbLive>(), da);
		DbLiveTestDatabase database = await DbLiveTestDatabase.DeployAsync(fixtureBuilder, dropDatabaseOnDispose: true);

		InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(() => database.DisposeAsync().AsTask());

		Assert.Equal("drop failed", ex.Message);
		Assert.Throws<ObjectDisposedException>(() => fixtureBuilder.Builder!.CreateTester());
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task FailedDeployment_DropsTheDatabaseWhenAsked_DisposesTheBuilder_AndThrowsItsError(bool dropDatabaseOnDispose)
	{
		IDbLive dbLive = Substitute.For<IDbLive>();
		dbLive.DeployAsync(Arg.Any<DeployParameters>()).ThrowsAsync(new InvalidOperationException("deployment failed"));
		IDbLiveDA da = Substitute.For<IDbLiveDA>();
		FixtureBuilder fixtureBuilder = new(dbLive, da);

		InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
			() => DbLiveTestDatabase.DeployAsync(fixtureBuilder, dropDatabaseOnDispose)
		);

		Assert.Equal("deployment failed", ex.Message);
		await da.Received(dropDatabaseOnDispose ? 1 : 0).DropDbAsync();
		Assert.Throws<ObjectDisposedException>(() => fixtureBuilder.Builder!.CreateTester());
	}

	[Fact]
	public async Task FailedDeployment_DropFails_ThrowsBothErrors()
	{
		InvalidOperationException deploymentError = new("deployment failed");
		TimeoutException dropError = new("drop failed");
		IDbLive dbLive = Substitute.For<IDbLive>();
		dbLive.DeployAsync(Arg.Any<DeployParameters>()).ThrowsAsync(deploymentError);
		IDbLiveDA da = Substitute.For<IDbLiveDA>();
		da.DropDbAsync().ThrowsAsync(dropError);
		FixtureBuilder fixtureBuilder = new(dbLive, da);

		AggregateException ex = await Assert.ThrowsAsync<AggregateException>(
			() => DbLiveTestDatabase.DeployAsync(fixtureBuilder, dropDatabaseOnDispose: true)
		);

		Assert.StartsWith("The deployment of the test database failed, and the database was not dropped after it.", ex.Message);
		Assert.Equal([deploymentError, dropError], ex.InnerExceptions);
		Assert.Throws<ObjectDisposedException>(() => fixtureBuilder.Builder!.CreateTester());
	}

	[Fact]
	public async Task DeployAsync_Null_Throws()
	{
		_ = await Assert.ThrowsAsync<ArgumentNullException>(() => DbLiveTestDatabase.DeployAsync(null!, dropDatabaseOnDispose: true));
	}

	private sealed class FixtureBuilder(IDbLive dbLive, IDbLiveDA da, IDbLiveTester? tester = null) : IDbLiveFixtureBuilder
	{
		public const string ConnectionString = "Server=test;Database=DbLive--1;User Id=sa;Password=secret";

		public DbLiveBuilder? Builder { get; private set; }

		public Task<DbLiveBuilder> GetBuilderAsync()
		{
			Builder = new DbLiveBuilder().SetDbConnection(ConnectionString).ConfigureServices(services => services
				.AddSingleton(dbLive)
				.AddSingleton(da)
				.AddSingleton(tester ?? Substitute.For<IDbLiveTester>()));
			return Task.FromResult(Builder);
		}

		public Assembly GetProjectAssembly() => typeof(FixtureBuilder).Assembly;
	}
}
