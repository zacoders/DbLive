namespace DbLive.Common.Settings;

internal class DbLiveSettings
{
	public TransactionWrapLevel TransactionWrapLevel { get; init; } = TransactionWrapLevel.Migration;

	public TranIsolationLevel TransactionIsolationLevel { get; init; } = TranIsolationLevel.ReadCommitted;

	public List<string> TestFilePatterns { get; init; } = ["test.*.sql", "t.*.sql", "*.test.sql", "*.t.sql"];

	public TranIsolationLevel TestsTransactionIsolationLevel { get; init; } = TranIsolationLevel.Serializable;

	public string BeforeDeployFolder { get; init; } = "BeforeDeploy";
	public string AfterDeployFolder { get; init; } = "AfterDeploy";

	public string MigrationsFolder { get; init; } = "Migrations";

	public bool EnforceTimestampVersion { get; set; } = false;

	public string CodeFolder { get; init; } = "Code";

	public IEnumerable<string> CodeSubFoldersDeploymentOrder { get; init; } = [];

	public string TestsFolder { get; init; } = "Tests";

	public TimeSpan DeploymentTimeout { get; init; } = TimeSpan.FromDays(1);
	/// <summary>
	/// Default timeout of a migration or breaking script, its transaction and its SQL command.
	/// An item settings file overrides it with <see cref="MigrationItemSettings.Timeout"/>.
	/// </summary>
	public TimeSpan MigrationTimeout { get; init; } = TimeSpan.FromHours(12);
	public TimeSpan BeforeDeployFolderTimeout { get; init; } = TimeSpan.FromHours(6);
	public TimeSpan AfterDeployFolderTimeout { get; init; } = TimeSpan.FromHours(6);
	public TimeSpan CodeItemTimeout { get; init; } = TimeSpan.FromSeconds(30);
	public TimeSpan UnitTestItemTimeout { get; init; } = TimeSpan.FromMinutes(1);

	// for the tests, not a key of settings.json: System.Text.Json reads only public properties, so the key fails as unknown.
	// A public getter with an internal setter would accept the key and ignore its value.
	internal bool LogSelfDeploy { get; set; } = false;

	public int NumberOfThreadsForCodeDeploy { get; set; } = 10;

	/// <summary>
	/// 1: a small SQL test takes milliseconds, and tests that share tables deadlock when they run in parallel, which costs seconds.
	/// </summary>
	public int NumberOfThreadsForTestsRun { get; set; } = 1;

	/// <summary>
	/// Optional project identity. When set, binds the target database on first deploy
	/// and blocks deployment if the stored value does not match.
	/// </summary>
	public string? ProjectId { get; init; }

	/// <summary>
	/// Controls behavior when applied migration files no longer match stored checksums.
	/// Strict (default) blocks deployment; Warn logs and continues.
	/// </summary>
	public MigrationChecksumMode MigrationChecksumMode { get; init; } = MigrationChecksumMode.Strict;

}
