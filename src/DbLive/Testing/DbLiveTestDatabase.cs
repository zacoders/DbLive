namespace DbLive.Testing;

/// <summary>
/// A test database for the SQL tests of a test class, in any test framework: <see cref="DeployAsync"/> gets a new database from a
/// fixture builder and deploys the project to it, <see cref="Tester"/> runs its SQL tests, <see cref="DisposeAsync"/> drops it.
/// Create it in the setup of the test class and dispose it in its cleanup; <c>DbLiveTestFixture</c> of <c>DbLive.xunit.v3</c> does that.
/// </summary>
/// <example>
/// <code>
/// await using DbLiveTestDatabase database = await DbLiveTestDatabase.DeployAsync(
///     new MsSqlContainerFixtureBuilder(typeof(MyDbMarker).Assembly), dropDatabaseOnDispose: true);
///
/// TestRunResult result = await database.Tester.RunTestAsync(Console.WriteLine, "Tests/Orders/select-order.test.sql");
/// </code>
/// </example>
public sealed class DbLiveTestDatabase : IAsyncDisposable
{
	private readonly DbLiveBuilder _builder;
	private readonly bool _dropDatabaseOnDispose;
	private int _disposed;

	private DbLiveTestDatabase(DbLiveBuilder builder, IDbLiveTester tester, string connectionString, bool dropDatabaseOnDispose)
	{
		_builder = builder;
		_dropDatabaseOnDispose = dropDatabaseOnDispose;
		Tester = tester;
		ConnectionString = connectionString;
	}

	/// <summary>
	/// The tester of the deployed database: one SQL test by its relative path (<see cref="IDbLiveTester.RunTestAsync"/>), or all of them.
	/// Not to be used after <see cref="DisposeAsync"/>.
	/// <para>
	/// A test of a migration (<c>Migrations/007.phones-moved.test.sql</c>) does not run in this database: <see cref="IDbLiveTester.RunTestAsync"/>
	/// gets one more new database from the fixture builder for it, and drops it after the test when <c>dropDatabaseOnDispose</c> is true.
	/// </para>
	/// </summary>
	public IDbLiveTester Tester { get; }

	/// <summary>
	/// The connection string of the deployed database, for C# tests that connect to it: the string that the fixture builder gave to
	/// <see cref="DbLiveBuilderExtensions.SetDbConnection"/>, unchanged, with the name of the new database.
	/// Nothing rolls back what a C# test commits, and the SQL tests of the same test database see it: give the C# tests a test
	/// database of their own.
	/// </summary>
	public string ConnectionString { get; }

	/// <summary>
	/// Gets a new database from <paramref name="fixtureBuilder"/> and deploys the project to it in one deployment: the migrations, the code
	/// and the breaking phase, without the SQL tests. A failed deployment drops the database when <paramref name="dropDatabaseOnDispose"/>
	/// is true and disposes the builder, then throws its error.
	/// </summary>
	/// <param name="fixtureBuilder">Gives the builder of a new database, and of one more for each test of a migration. The test database
	/// disposes the builders.</param>
	/// <param name="dropDatabaseOnDispose">Drops the database in <see cref="DisposeAsync"/>, and after a failed deployment. Also drops the
	/// database of each test of a migration, right after the test.</param>
	/// <returns>The deployed test database. Dispose it after the tests.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="fixtureBuilder"/> is null.</exception>
	/// <exception cref="AggregateException">The deployment failed, and so did the drop of the database after it: both errors.</exception>
	/// <remarks>Any error of the deployment (Section 17 of the docs) is thrown as it is.</remarks>
	public static async Task<DbLiveTestDatabase> DeployAsync(IDbLiveFixtureBuilder fixtureBuilder, bool dropDatabaseOnDispose)
	{
		ArgumentNullException.ThrowIfNull(fixtureBuilder);

		DbLiveBuilder builder = await fixtureBuilder.GetBuilderAsync().ConfigureAwait(false);

		try
		{
			IDbLive deployer = builder.CreateDeployer();
			TestDatabaseTester tester = new(
				builder.CreateTester(),
				builder.CreateProject,
				new MigrationTestRunner(fixtureBuilder, builder, dropDatabaseOnDispose)
			);
			string connectionString = builder.GetRequiredService<IDbLiveDbConnection>().ConnectionString;

			await deployer.DeployAsync(new DeployParameters
			{
				CreateDbIfNotExists = true,
				DeployBreaking = true,
				DeployCode = true,
				DeployMigrations = true
			}).ConfigureAwait(false);

			return new DbLiveTestDatabase(builder, tester, connectionString, dropDatabaseOnDispose);
		}
		catch (Exception deploymentError)
		{
			// the caller gets no object to dispose: the database and the builder are cleaned up here.
			Exception? dropError = null;

			if (dropDatabaseOnDispose)
			{
				try
				{
					await DropDatabaseAsync(builder).ConfigureAwait(false);
				}
				catch (Exception ex)
				{
					dropError = ex;
				}
			}

			await builder.DisposeAsync().ConfigureAwait(false);

			// a test framework has no output for the setup of a class to write the error of the drop to: both errors are thrown.
			if (dropError is not null)
			{
				throw new AggregateException("The deployment of the test database failed, and the database was not dropped after it.", deploymentError, dropError);
			}

			throw;
		}
	}

	/// <summary>
	/// Drops the database when <c>dropDatabaseOnDispose</c> is true, also when the drop fails disposes the builder. A second call does nothing.
	/// The drop ends the sessions still open in the database, also the idle connections of the pool.
	/// </summary>
	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposed, 1) == 1)
		{
			return;
		}

		try
		{
			if (_dropDatabaseOnDispose)
			{
				await DropDatabaseAsync(_builder).ConfigureAwait(false);
			}
		}
		finally
		{
			await _builder.DisposeAsync().ConfigureAwait(false);
		}
	}

	internal static Task DropDatabaseAsync(DbLiveBuilder builder)
		=> builder.GetRequiredService<IDbLiveDA>().DropDbAsync();
}
