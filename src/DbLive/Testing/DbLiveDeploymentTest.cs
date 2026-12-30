namespace DbLive.Testing;

/// <summary>
/// The deployment test of a project, in any test framework: three deployments as in production, the SQL tests and the schema check.
/// Call <see cref="RunAsync"/> in one test; <c>DeploymentTest</c> of <c>DbLive.xunit.v3</c> does that.
/// </summary>
/// <example>
/// <code>
/// await DbLiveDeploymentTest.RunAsync(
///     new MsSqlContainerFixtureBuilder(typeof(MyDbMarker).Assembly), TestContext.WriteLine, dropDatabaseOnComplete: true);
/// </code>
/// </example>
public static class DbLiveDeploymentTest
{
	internal const string NotDroppedMessage = "The database was not dropped after the failed deployment";

	/// <summary>
	/// Gets a new database from <paramref name="fixtureBuilder"/> and deploys the project to it as production does: the release, then the
	/// breaking phase, then the breaking phase again, which must not change the schema. The SQL tests run after the release and after the
	/// first breaking phase. Then drops the database when <paramref name="dropDatabaseOnComplete"/> is true, also after a failed
	/// deployment, and disposes the builder.
	/// </summary>
	/// <param name="fixtureBuilder">Gives the builder of a new database; disposed at the end.</param>
	/// <param name="writeLine">Gets the log of DbLive (<see cref="DbLiveBuilderExtensions.LogTo(DbLiveBuilder, Action{string}, Microsoft.Extensions.Logging.LogLevel)"/>)
	/// and the error of a drop after a failed deployment, which does not replace the error of the deployment.</param>
	/// <param name="dropDatabaseOnComplete">Drops the database at the end, also when the deployment fails.</param>
	/// <exception cref="ArgumentNullException"><paramref name="fixtureBuilder"/> or <paramref name="writeLine"/> is null.</exception>
	/// <exception cref="UnitTestsFailedException">A SQL test failed.</exception>
	/// <exception cref="SchemaChangedException">The second breaking deployment changed the schema; the message lists the differences.</exception>
	/// <remarks>Any error of a deployment (Section 17 of the docs) is thrown as it is.</remarks>
	public static async Task RunAsync(IDbLiveFixtureBuilder fixtureBuilder, Action<string> writeLine, bool dropDatabaseOnComplete)
	{
		ArgumentNullException.ThrowIfNull(fixtureBuilder);
		ArgumentNullException.ThrowIfNull(writeLine);

		DbLiveBuilder builder = await fixtureBuilder.GetBuilderAsync().ConfigureAwait(false);

		try
		{
			try
			{
				await DeployAsProductionAsync(builder.LogTo(writeLine)).ConfigureAwait(false);
			}
			catch when (dropDatabaseOnComplete)
			{
				// the error of the deployment is the result of the test: an error of the drop does not replace it.
				await TryDropDatabaseAsync(builder, writeLine).ConfigureAwait(false);
				throw;
			}

			if (dropDatabaseOnComplete)
			{
				await DbLiveTestDatabase.DropDatabaseAsync(builder).ConfigureAwait(false);
			}
		}
		finally
		{
			await builder.DisposeAsync().ConfigureAwait(false);
		}
	}

	private static async Task DeployAsProductionAsync(DbLiveBuilder builder)
	{
		IDbLive deployer = builder.CreateDeployer();
		IDbLiveTester tester = builder.CreateTester();

		// the release is deployed, its breaking changes are not: old application instances still run.
		DeployParameters deployParams = new()
		{
			CreateDbIfNotExists = true,
			DeployBreaking = false,
			DeployCode = true,
			DeployMigrations = true
		};

		await deployer.DeployAsync(deployParams).ConfigureAwait(false);
		await tester.RunAllTestsAsync().ConfigureAwait(false);

		// a separate breaking run, as in production: the breaking phase guard passes after a normal deployment.
		await deployer.DeployAsync(DeployParameters.Breaking).ConfigureAwait(false);
		await tester.RunAllTestsAsync().ConfigureAwait(false);

		IDbLiveDA da = builder.GetRequiredService<IDbLiveDA>();
		SchemaSnapshot beforeSecondRun = await da.GetSchemaSnapshotAsync().ConfigureAwait(false);

		// the second breaking run: code breaking scripts run again (they must be idempotent),
		// and BeforeDeploy/AfterDeploy scripts run a third time.
		await deployer.DeployAsync(DeployParameters.Breaking).ConfigureAwait(false);

		SchemaDiff diff = SchemaDiff.Compare(beforeSecondRun, await da.GetSchemaSnapshotAsync().ConfigureAwait(false));

		if (!diff.IsEmpty)
		{
			throw new SchemaChangedException(
				"Deployment test: a second breaking deployment changed the schema. The breaking scripts of the Code folder and the BeforeDeploy/AfterDeploy scripts run again on it and must not change the schema:",
				diff
			);
		}
	}

	private static async Task TryDropDatabaseAsync(DbLiveBuilder builder, Action<string> writeLine)
	{
		try
		{
			await DbLiveTestDatabase.DropDatabaseAsync(builder).ConfigureAwait(false);
		}
		catch (Exception ex)
		{
			writeLine($"{NotDroppedMessage}: {ex}");
		}
	}
}
