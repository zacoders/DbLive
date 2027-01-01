using DbLive.Testing;
using System.Reflection;
using Xunit;

namespace DbLive.xunit;

/// <summary>
/// The fixture of the <c>[SqlFact]</c> tests of a class: deploys the project once into a new database before the tests of the class,
/// and drops the database after them. Derive a class with a public parameterless constructor from it, and name that class in
/// <c>IClassFixture&lt;T&gt;</c> of the test class: <see cref="SqlFactAttribute"/> reads the SQL tests of its project.
/// </summary>
/// <example>
/// <code>
/// public class MyDbTestFixture()
///     : DbLiveTestFixture(new MsSqlContainerFixtureBuilder(typeof(MyDbMarker).Assembly), dropDatabaseOnComplete: true);
/// </code>
/// </example>
/// <param name="fixtureBuilder">Gives the builder of a new database, one more for each test of a migration, and the SQL project assembly,
/// from which discovery reads the tests.</param>
/// <param name="dropDatabaseOnComplete">Drops the database after the tests of the class, and the database of each test of a migration
/// right after the test.</param>
public class DbLiveTestFixture(
		IDbLiveFixtureBuilder fixtureBuilder,
		bool dropDatabaseOnComplete
	)
	: IAsyncLifetime
{
	private DbLiveTestDatabase? _database;

	/// <summary>
	/// The tester of the database that <see cref="InitializeAsync"/> deployed. xUnit initializes the fixture before the tests of the class.
	/// </summary>
	/// <exception cref="InvalidOperationException">Read before <see cref="InitializeAsync"/>.</exception>
	public IDbLiveTester Tester => Database.Tester;

	/// <summary>
	/// The connection string of the database that <see cref="InitializeAsync"/> deployed, for C# tests that connect to it
	/// (<see cref="DbLiveTestDatabase.ConnectionString"/>). Nothing rolls back what a C# test commits, and the SQL tests of the same
	/// class see it: give the C# tests a test class of their own, with the same fixture type; it gets a database of its own.
	/// </summary>
	/// <exception cref="InvalidOperationException">Read before <see cref="InitializeAsync"/>.</exception>
	public string ConnectionString => Database.ConnectionString;

	private DbLiveTestDatabase Database => _database
		?? throw new InvalidOperationException("The fixture is not initialized: xUnit calls InitializeAsync before the tests of the class that has it as IClassFixture.");

	internal Assembly GetProjectAssembly() => fixtureBuilder.GetProjectAssembly();

	/// <summary>
	/// Gets a new database from the fixture builder and deploys the project to it: the migrations, the code and the breaking phase,
	/// without the SQL tests. xUnit calls it before the tests of the class. Calls <see cref="DbLiveTestDatabase.DeployAsync"/>.
	/// </summary>
	public async ValueTask InitializeAsync()
	{
		_database = await DbLiveTestDatabase.DeployAsync(fixtureBuilder, dropDatabaseOnComplete).ConfigureAwait(false);
	}

	/// <summary>
	/// Drops the database when <c>dropDatabaseOnComplete</c> is true, and disposes the builder. xUnit calls it after the tests of the class.
	/// </summary>
	public async ValueTask DisposeAsync()
	{
		if (_database is not null)
		{
			await _database.DisposeAsync().ConfigureAwait(false);
		}
	}
}
