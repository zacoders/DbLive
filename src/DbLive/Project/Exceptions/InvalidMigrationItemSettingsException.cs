namespace DbLive;

/// <summary>
/// The settings file of a migration or breaking script (<c>007.phones.settings.json</c> of <c>007.phones.sql</c>,
/// <c>007.breaking.settings.json</c> of <c>007.breaking.sql</c>) has an unknown key, a wrong value (<c>null</c>, an enum value that is not the
/// name of a value, such as a number, a <c>Timeout</c> that is not <c>"hh:mm:ss"</c> or <c>"d.hh:mm:ss"</c>), invalid JSON,
/// or <c>"TransactionWrapLevel": "Deployment"</c>.
/// Its keys are <c>TransactionWrapLevel</c>, <c>TransactionIsolationLevel</c> and <c>Timeout</c>. Nothing ran.
/// </summary>
[ExcludeFromCodeCoverage]
public sealed class InvalidMigrationItemSettingsException : Exception
{
	internal InvalidMigrationItemSettingsException(string relativePath, string error)
		: base($"Invalid migration settings file {relativePath}: {error}")
	{
		RelativePath = relativePath;
	}

	internal InvalidMigrationItemSettingsException(string relativePath, string error, Exception innerException)
		: base($"Invalid migration settings file {relativePath}: {error}", innerException)
	{
		RelativePath = relativePath;
	}

	/// <summary>
	/// The relative path of the settings file.
	/// </summary>
	public string RelativePath { get; private set; }
}
