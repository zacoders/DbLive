namespace DbLive.Tests.Deployers;

public class DbLiveTests
{
	[Fact]
	public async Task DeployAsync()
	{
		// Arrange
		MockSet mockSet = new();

		//mockSet.DbLiveInternalDeployer.SelfDeployProjectInternal();

		DbLive dbLive = mockSet.CreateUsingMocks<DbLive>();

		DeployParameters parameters = new()
		{
			CreateDbIfNotExists = true
		};

		// Act
		await dbLive.DeployAsync(parameters);

		// Assert
		await mockSet.DbLiveDA.Received().CreateDBAsync();
		await mockSet.DbLiveDA.DidNotReceive().CheckDatabaseExistsAsync();
		await mockSet.DbLiveSelfDeployer.Received().DeployAsync();
		await mockSet.DbLiveInternalDeployer.Received().DeployAsync(Arg.Any<ProjectSnapshot>(), Arg.Is(parameters));
	}


	[Fact]
	public async Task Deploy_DoNotCreateDatabase()
	{
		// Arrange
		MockSet mockSet = new();

		DbLive dbLive = mockSet.CreateUsingMocks<DbLive>();

		DeployParameters parameters = new()
		{
			CreateDbIfNotExists = false
		};

		// Act
		await dbLive.DeployAsync(parameters);

		// Assert
		await mockSet.DbLiveDA.DidNotReceive().CreateDBAsync();
		await mockSet.DbLiveDA.Received(1).CheckDatabaseExistsAsync();
		await mockSet.DbLiveSelfDeployer.Received().DeployAsync();
		await mockSet.DbLiveInternalDeployer.Received().DeployAsync(Arg.Any<ProjectSnapshot>(), Arg.Is(parameters));
	}

	[Fact]
	public async Task Deploy_stops_when_the_database_does_not_exist()
	{
		MockSet mockSet = new();
		mockSet.DbLiveDA.CheckDatabaseExistsAsync()
			.Returns(Task.FromException(new DatabaseNotFoundException("MyDb", "localhost", new Exception("cannot open"))));

		DbLive dbLive = mockSet.CreateUsingMocks<DbLive>();

		DatabaseNotFoundException ex = await Assert.ThrowsAsync<DatabaseNotFoundException>(
			() => dbLive.DeployAsync(DeployParameters.Default)
		);

		Assert.Equal(
			"Database 'MyDb' does not exist on server 'localhost'. Check the database name in the connection string. A deployment creates the database only with DeployParameters.CreateDbIfNotExists = true.",
			ex.Message
		);
		await mockSet.DbLiveSelfDeployer.DidNotReceive().DeployAsync();
		await mockSet.DbLiveInternalDeployer.DidNotReceiveWithAnyArgs().DeployAsync(default!, default!);
	}

	[Fact]
	public async Task ProjectId_is_checked_before_the_self_deployment_and_bound_after_it()
	{
		MockSet mockSet = new();

		DbLive dbLive = mockSet.CreateUsingMocks<DbLive>();

		await dbLive.DeployAsync(DeployParameters.Default);

		Received.InOrder(() =>
		{
			mockSet.ProjectIdValidator.ValidateAsync();
			mockSet.DbLiveSelfDeployer.DeployAsync();
			mockSet.ProjectIdValidator.BindAsync();
			mockSet.DbLiveInternalDeployer.DeployAsync(Arg.Any<ProjectSnapshot>(), DeployParameters.Default);
		});
	}

	[Fact]
	public async Task Project_is_loaded_first_and_deployed_after_the_self_deployment()
	{
		MockSet mockSet = new();
		ProjectSnapshot project = ProjectSnapshots.Empty with { Migrations = [] };
		mockSet.ProjectLoader.LoadAsync().Returns(project);

		DbLive dbLive = mockSet.CreateUsingMocks<DbLive>();

		await dbLive.DeployAsync(DeployParameters.Default);

		Received.InOrder(() =>
		{
			mockSet.ProjectLoader.LoadAsync();
			mockSet.DbLiveDA.CheckDatabaseExistsAsync();
			mockSet.DbLiveDA.AcquireDeploymentLockAsync();
			mockSet.ProjectIdValidator.ValidateAsync();
			mockSet.DbLiveSelfDeployer.DeployAsync();
			mockSet.ProjectIdValidator.BindAsync();
			mockSet.DbLiveInternalDeployer.DeployAsync(project, DeployParameters.Default);
		});
	}

	[Fact]
	public async Task Deployment_lock_is_taken_once_the_database_exists_and_released_at_the_end()
	{
		MockSet mockSet = new();
		IAsyncDisposable deploymentLock = Substitute.For<IAsyncDisposable>();
		mockSet.DbLiveDA.AcquireDeploymentLockAsync().Returns(deploymentLock);

		DbLive dbLive = mockSet.CreateUsingMocks<DbLive>();

		await dbLive.DeployAsync(DeployParameters.Default with { RecreateDatabase = true });

		Received.InOrder(() =>
		{
			mockSet.DbLiveDA.DropDbAsync();
			mockSet.DbLiveDA.CreateDBAsync();
			mockSet.DbLiveDA.AcquireDeploymentLockAsync();
			mockSet.ProjectIdValidator.ValidateAsync();
			mockSet.DbLiveSelfDeployer.DeployAsync();
			mockSet.ProjectIdValidator.BindAsync();
			mockSet.DbLiveInternalDeployer.DeployAsync(Arg.Any<ProjectSnapshot>(), Arg.Any<DeployParameters>());
			deploymentLock.DisposeAsync();
		});
		await mockSet.DbLiveDA.Received(1).AcquireDeploymentLockAsync();
		await deploymentLock.Received(1).DisposeAsync();
	}

	[Fact]
	public async Task Data_access_is_told_after_the_project_is_deployed()
	{
		// on PostgreSQL it reloads the types: without it the SQL tests in the process of the deployment could not read the enums and
		// domains that the deployment created (0096-165).
		MockSet mockSet = new();
		IAsyncDisposable deploymentLock = Substitute.For<IAsyncDisposable>();
		mockSet.DbLiveDA.AcquireDeploymentLockAsync().Returns(deploymentLock);

		DbLive dbLive = mockSet.CreateUsingMocks<DbLive>();

		await dbLive.DeployAsync(DeployParameters.Breaking);

		Received.InOrder(() =>
		{
			mockSet.DbLiveInternalDeployer.DeployAsync(Arg.Any<ProjectSnapshot>(), DeployParameters.Breaking);
			mockSet.DbLiveDA.OnDeployedAsync();
			deploymentLock.DisposeAsync();
		});
		await mockSet.DbLiveDA.Received(1).OnDeployedAsync();
	}

	[Fact]
	public async Task Error_after_the_deployment_is_thrown_and_logged_as_committed()
	{
		// the types of the process stay stale: a warning would let them fail later, far from the cause. Run again, it reloads them.
		MockSet mockSet = new();
		IAsyncDisposable deploymentLock = Substitute.For<IAsyncDisposable>();
		mockSet.DbLiveDA.AcquireDeploymentLockAsync().Returns(deploymentLock);
		InvalidOperationException reloadError = new("connection is broken");
		mockSet.DbLiveDA.OnDeployedAsync().Returns(Task.FromException(reloadError));

		DbLive dbLive = mockSet.CreateUsingMocks<DbLive>();

		InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
			() => dbLive.DeployAsync(DeployParameters.Default)
		);

		Assert.Same(reloadError, ex);
		mockSet.Logger.Received(1).Error(reloadError, Arg.Is<string>(m => m.StartsWith("The deployment is committed, but the types of the database were not reloaded", StringComparison.Ordinal)));
		await deploymentLock.Received(1).DisposeAsync();
	}

	[Fact]
	public async Task Data_access_is_not_told_when_the_deployment_fails()
	{
		MockSet mockSet = new();
		mockSet.DbLiveInternalDeployer.DeployAsync(Arg.Any<ProjectSnapshot>(), Arg.Any<DeployParameters>())
			.Returns(Task.FromException(new InvalidOperationException("migration failed")));

		DbLive dbLive = mockSet.CreateUsingMocks<DbLive>();

		_ = await Assert.ThrowsAsync<InvalidOperationException>(() => dbLive.DeployAsync(DeployParameters.Default));

		await mockSet.DbLiveDA.DidNotReceive().OnDeployedAsync();
	}

	[Fact]
	public async Task Deployment_lock_is_released_when_the_deployment_fails()
	{
		MockSet mockSet = new();
		IAsyncDisposable deploymentLock = Substitute.For<IAsyncDisposable>();
		mockSet.DbLiveDA.AcquireDeploymentLockAsync().Returns(deploymentLock);
		mockSet.DbLiveInternalDeployer.DeployAsync(Arg.Any<ProjectSnapshot>(), Arg.Any<DeployParameters>())
			.Returns(Task.FromException(new InvalidOperationException("migration failed")));

		DbLive dbLive = mockSet.CreateUsingMocks<DbLive>();

		InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
			() => dbLive.DeployAsync(DeployParameters.Default)
		);

		Assert.Equal("migration failed", ex.Message);
		await deploymentLock.Received(1).DisposeAsync();
	}

	[Fact]
	public async Task Error_of_the_lock_release_is_a_warning_after_a_deployment_that_succeeded()
	{
		// a device on the way dropped the idle connection of the lock: the deployment did its work.
		MockSet mockSet = new();
		IAsyncDisposable deploymentLock = Substitute.For<IAsyncDisposable>();
		InvalidOperationException releaseError = new("connection is broken");
		deploymentLock.DisposeAsync().Returns(ValueTask.FromException(releaseError));
		mockSet.DbLiveDA.AcquireDeploymentLockAsync().Returns(deploymentLock);

		DbLive dbLive = mockSet.CreateUsingMocks<DbLive>();

		await dbLive.DeployAsync(DeployParameters.Default);

		mockSet.Logger.Received(1).Warning(releaseError, Arg.Is<string>(m => m.StartsWith("The deployment lock was not released", StringComparison.Ordinal)));
	}

	[Fact]
	public async Task Error_of_the_lock_release_does_not_replace_the_error_of_the_deployment()
	{
		MockSet mockSet = new();
		IAsyncDisposable deploymentLock = Substitute.For<IAsyncDisposable>();
		InvalidOperationException releaseError = new("connection is broken");
		deploymentLock.DisposeAsync().Returns(ValueTask.FromException(releaseError));
		mockSet.DbLiveDA.AcquireDeploymentLockAsync().Returns(deploymentLock);
		mockSet.DbLiveInternalDeployer.DeployAsync(Arg.Any<ProjectSnapshot>(), Arg.Any<DeployParameters>())
			.Returns(Task.FromException(new InvalidOperationException("migration failed")));

		DbLive dbLive = mockSet.CreateUsingMocks<DbLive>();

		InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(
			() => dbLive.DeployAsync(DeployParameters.Default)
		);

		Assert.Equal("migration failed", ex.Message);
		mockSet.Logger.Received(1).Warning(releaseError, Arg.Any<string>());
	}

	[Fact]
	public async Task Running_deployment_stops_the_second_before_it_reads_the_dblive_tables()
	{
		MockSet mockSet = new();
		mockSet.DbLiveDA.AcquireDeploymentLockAsync()
			.Returns(Task.FromException<IAsyncDisposable>(new DeploymentInProgressException("MyDb", "localhost")));

		DbLive dbLive = mockSet.CreateUsingMocks<DbLive>();

		DeploymentInProgressException ex = await Assert.ThrowsAsync<DeploymentInProgressException>(
			() => dbLive.DeployAsync(DeployParameters.Default)
		);

		Assert.Equal(
			"Another deployment of database 'MyDb' on server 'localhost' is running: DbLive deploys a database one deployment at a time, "
			+ "and this deployment stopped before it changed anything. Run it again when the other one ends, and let the pipeline run one deployment "
			+ "of the database at a time. When no deployment runs, the lock is held by the session of one that lost its connection: "
			+ "see \"One deployment at a time\" in the DbLive docs.",
			ex.Message
		);
		Assert.Empty(mockSet.ProjectIdValidator.ReceivedCalls());
		Assert.Empty(mockSet.DbLiveSelfDeployer.ReceivedCalls());
		Assert.Empty(mockSet.DbLiveInternalDeployer.ReceivedCalls());
	}

	[Theory]
	[MemberData(nameof(AllDeployParameters))]
	public async Task Error_of_the_project_stops_the_deployment_before_the_server_is_touched(DeployParameters parameters)
	{
		// an undo script left in the project after the upgrade to 2.0.
		MockSet mockSet = new();
		mockSet.ProjectLoader.LoadAsync()
			.Returns(Task.FromException<ProjectSnapshot>(new UndoNotSupportedException("Migrations/001.undo.sql")));

		DbLive dbLive = mockSet.CreateUsingMocks<DbLive>();

		_ = await Assert.ThrowsAsync<UndoNotSupportedException>(() => dbLive.DeployAsync(parameters));

		// no database is created or recreated, and the self-migrations do not run: an older DbLive can still deploy the database.
		// Only the check of the connection string ran, which does not connect.
		Assert.Equal([nameof(IDbLiveDA.CheckConnectionString)], mockSet.DbLiveDA.ReceivedCalls().Select(call => call.GetMethodInfo().Name));
		Assert.Empty(mockSet.ProjectIdValidator.ReceivedCalls());
		Assert.Empty(mockSet.DbLiveSelfDeployer.ReceivedCalls());
		Assert.Empty(mockSet.DbLiveInternalDeployer.ReceivedCalls());
	}

	[Fact]
	public async Task Unsupported_connection_string_stops_the_deployment_before_anything_else()
	{
		MockSet mockSet = new();
		mockSet.DbLiveDA.When(da => da.CheckConnectionString()).Do(_ => throw ConnectionStringNotSupported.Pooling());

		DbLive dbLive = mockSet.CreateUsingMocks<DbLive>();

		NotSupportedException ex = await Assert.ThrowsAsync<NotSupportedException>(() => dbLive.DeployAsync(DeployParameters.Default));

		Assert.Equal(ConnectionStringNotSupported.Pooling().Message, ex.Message);
		Assert.Equal([nameof(IDbLiveDA.CheckConnectionString)], mockSet.DbLiveDA.ReceivedCalls().Select(call => call.GetMethodInfo().Name));
		Assert.Empty(mockSet.ProjectLoader.ReceivedCalls());
		Assert.Empty(mockSet.DbLiveSelfDeployer.ReceivedCalls());
	}

	[Theory]
	[InlineData(TransactionScopeAsyncFlowOption.Enabled)]
	// the default of TransactionScope: the scope is only seen until the first await that goes on on another thread.
	[InlineData(TransactionScopeAsyncFlowOption.Suppress)]
	public async Task Transaction_of_the_caller_stops_the_deployment_before_anything_else(TransactionScopeAsyncFlowOption asyncFlow)
	{
		MockSet mockSet = new();
		DbLive dbLive = mockSet.CreateUsingMocks<DbLive>();

		Task deployment;
		using (new TransactionScope(asyncFlow))
		{
			deployment = dbLive.DeployAsync(DeployParameters.Default);
		}

		NotSupportedException ex = await Assert.ThrowsAsync<NotSupportedException>(() => deployment);

		Assert.Equal(
			"DeployAsync was called inside a transaction of the calling code (TransactionScope), which DbLive does not support: "
			+ "DbLive opens and commits its transactions itself, as TransactionWrapLevel in settings.json says. "
			+ "Call DeployAsync outside the TransactionScope.",
			ex.Message
		);
		Assert.Empty(mockSet.DbLiveDA.ReceivedCalls());
		Assert.Empty(mockSet.ProjectLoader.ReceivedCalls());
		Assert.Empty(mockSet.DbLiveSelfDeployer.ReceivedCalls());
	}

	[Fact]
	public async Task Deployment_runs_where_the_transaction_of_the_caller_is_suppressed()
	{
		MockSet mockSet = new();
		DbLive dbLive = mockSet.CreateUsingMocks<DbLive>();

		Task deployment;
		using (new TransactionScope(TransactionScopeAsyncFlowOption.Enabled))
		using (new TransactionScope(TransactionScopeOption.Suppress, TransactionScopeAsyncFlowOption.Enabled))
		{
			deployment = dbLive.DeployAsync(DeployParameters.Default);
		}

		await deployment;

		await mockSet.DbLiveInternalDeployer.Received(1).DeployAsync(Arg.Any<ProjectSnapshot>(), DeployParameters.Default);
	}

	public static TheoryData<DeployParameters> AllDeployParameters() =>
	[
		DeployParameters.Default,
		DeployParameters.Breaking,
		DeployParameters.Default with { CreateDbIfNotExists = true },
		DeployParameters.Default with { RecreateDatabase = true }
	];

	[Fact]
	public async Task Database_of_another_project_stops_the_deployment_before_the_self_deployment()
	{
		MockSet mockSet = new();
		mockSet.ProjectIdValidator.ValidateAsync()
			.Returns(Task.FromException(new ProjectIdMismatchException("ProjectId mismatch.")));

		DbLive dbLive = mockSet.CreateUsingMocks<DbLive>();

		_ = await Assert.ThrowsAsync<ProjectIdMismatchException>(() => dbLive.DeployAsync(DeployParameters.Default));

		// the self-migrations would change the dblive tables of the other project.
		await mockSet.DbLiveSelfDeployer.DidNotReceive().DeployAsync();
		await mockSet.ProjectIdValidator.DidNotReceive().BindAsync();
		await mockSet.DbLiveInternalDeployer.DidNotReceiveWithAnyArgs().DeployAsync(default!, default!);
	}

	/// <summary>
	/// For the tests of migrations: the code, its breaking scripts and AfterDeploy may need a table of a later migration.
	/// </summary>
	[Fact]
	public async Task Deploy_up_to_a_migration_deploys_only_the_migrations_up_to_it_and_BeforeDeploy()
	{
		MockSet mockSet = new();
		GenericItem script = new() { Name = "a.sql", FileData = new FileData { Content = "", RelativePath = "a.sql" } };
		Migration[] migrations = [.. new long[] { 5, 6, 7, 8 }.Select(version => new Migration { Version = version, Items = [] })];
		mockSet.ProjectLoader.LoadAsync().Returns(new ProjectSnapshot
		{
			Migrations = migrations,
			CodeGroups = [new CodeGroup { Path = "Code" }],
			CodeBreakingItems = [script],
			BeforeDeployItems = [script],
			AfterDeployItems = [script]
		});
		DeployParameters parameters = new() { UpToMigrationVersion = 6 };

		await mockSet.CreateUsingMocks<DbLive>().DeployAsync(parameters);

		await mockSet.DbLiveInternalDeployer.Received(1).DeployAsync(
			Arg.Is<ProjectSnapshot>(p =>
				p.Migrations.SequenceEqual(migrations.Take(2))
				&& p.BeforeDeployItems.Count == 1
				&& p.CodeGroups.Count == 0
				&& p.CodeBreakingItems.Count == 0
				&& p.AfterDeployItems.Count == 0),
			parameters
		);
	}

	[Fact]
	public void Database_is_not_created_by_default()
	{
		// a typo in the database name of a production connection string must fail, not create an empty database.
		Assert.False(new DeployParameters().CreateDbIfNotExists);
		Assert.False(DeployParameters.Default.CreateDbIfNotExists);
		Assert.False(DeployParameters.Breaking.CreateDbIfNotExists);
	}


	[Fact]
	public async Task Deploy_with_RecreateDatabase()
	{
		// Arrange
		MockSet mockSet = new();

		//mockSet.DbLiveInternalDeployer.SelfDeployProjectInternal();

		DbLive dbLive = mockSet.CreateUsingMocks<DbLive>();

		DeployParameters parameters = new()
		{
			RecreateDatabase = true
		};

		// Act
		await dbLive.DeployAsync(parameters);

		// Assert
		await mockSet.DbLiveDA.Received().DropDbAsync();
		await mockSet.DbLiveDA.Received().CreateDBAsync();
		await mockSet.DbLiveSelfDeployer.Received().DeployAsync();
		await mockSet.DbLiveInternalDeployer.Received().DeployAsync(Arg.Any<ProjectSnapshot>(), Arg.Is(parameters));
	}
}