namespace DbLive.Common.Settings;

/// <summary>
/// Settings file of one migration or breaking script, with the name of the script: <c>007.phones.settings.json</c> of
/// <c>007.phones.sql</c>, <c>007.breaking.settings.json</c> of <c>007.breaking.sql</c>.
/// A missing key falls back to the project settings.
/// </summary>
internal record MigrationItemSettings
{
	/// <summary>
	/// <see cref="TransactionWrapLevel.Migration"/> or <see cref="TransactionWrapLevel.None"/>,
	/// <see cref="TransactionWrapLevel.Deployment"/> is a project setting only.
	/// </summary>
	public TransactionWrapLevel? TransactionWrapLevel { get; init; }

	public TranIsolationLevel? TransactionIsolationLevel { get; init; }

	/// <summary>
	/// Transaction and command timeout of the item. Defaults to the project <see cref="DbLiveSettings.MigrationTimeout"/>.
	/// </summary>
	public TimeSpan? Timeout { get; init; }
}
