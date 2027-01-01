using DbLive.Testing;
using Xunit;

namespace DbLive.xunit;

/// <summary>
/// The deployment test of a project, the test of <see cref="SqlDeployFactAttribute"/>. Not an xUnit fixture: the test creates it
/// with <c>new</c> and calls <see cref="DeployAsync"/>, which gets the database, deploys and drops it.
/// </summary>
/// <param name="fixtureBuilder">Gives the builder of a new database; <see cref="DeployAsync"/> disposes it.</param>
/// <param name="dropDatabaseOnComplete">Drops the database at the end of <see cref="DeployAsync"/>, also when the deployment fails.</param>
public sealed class DeploymentTest(
		IDbLiveFixtureBuilder fixtureBuilder,
		bool dropDatabaseOnComplete
	)
{
	/// <summary>
	/// Deploys the project to a new database as production does: the release, then the breaking phase, then the breaking
	/// phase again, which must not change the schema. The SQL tests run after the release and after the first breaking phase.
	/// Then drops the database when <c>dropDatabaseOnComplete</c> is true, also after a failed deployment, and disposes the builder.
	/// The log of DbLive goes to <paramref name="output"/>. Calls <see cref="DbLiveDeploymentTest.RunAsync"/>.
	/// </summary>
	/// <param name="output">The output of the test, from its constructor or <c>TestContext.Current.TestOutputHelper</c>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="output"/> is null.</exception>
	public Task DeployAsync(ITestOutputHelper output)
	{
		ArgumentNullException.ThrowIfNull(output);

		return DbLiveDeploymentTest.RunAsync(fixtureBuilder, output.WriteLine, dropDatabaseOnComplete);
	}
}
