using DbLive.PostgreSQL;
using Npgsql;

namespace DbLive.Tool;

internal sealed class PostgreSqlProvider : IProvider
{
	public string Name => "postgresql";

	/// <summary>The connection string of Npgsql, or a URI.</summary>
	public string ReadConnectionString(string value)
	{
		NpgsqlConnectionStringBuilder builder = Read(value);

		// By default Npgsql tries the encryption of Kerberos before TLS. The image has no Kerberos library, so it cannot work there, and
		// .NET writes "Cannot load library libgssapi_krb5.so.2" to the console on every run, which reads as an error of the tool.
		if (!builder.ShouldSerialize("GSS Encryption Mode")) builder.GssEncryptionMode = GssEncryptionMode.Disable;

		return builder.ConnectionString;
	}

	private static NpgsqlConnectionStringBuilder Read(string value)
	{
		if (PostgreSqlUri.IsUri(value)) return new(PostgreSqlUri.ToConnectionString(value));

		try
		{
			return new(value);
		}
		catch (Exception ex) when (ex is ArgumentException or FormatException)
		{
			throw new UsageException(
				$"{CommandLineTool.ConnectionVariable} is not a valid connection string of Npgsql: a key is not known, or a value is wrong. "
				+ "The form is Host=...;Port=5432;Database=...;Username=...;Password=..., or a URI: postgresql://user:password@host:5432/database. "
				+ "A value with a semicolon or a quote stands in quotes: Password=\"...\". The string is not shown here, because it has the password."
			);
		}
	}

	public void CheckDatabaseName(string connectionString)
	{
		if (!string.IsNullOrWhiteSpace(new NpgsqlConnectionStringBuilder(connectionString).Database)) return;

		throw new UsageException(
			$"{CommandLineTool.ConnectionVariable} does not name the database to deploy to. "
			+ "Add it to the connection string, Host=...;Database=...;Username=...;Password=..., "
			+ "or to the end of the URI: postgresql://user:password@host:5432/database."
		);
	}

	public string ToTestDatabase(string connectionString) =>
		PostgreSqlFixtureBuilder.WithErrorDetail(connectionString).SetRandomPostgreSqlDatabaseName();

	public DbLiveBuilder AddTo(DbLiveBuilder builder) => builder.PostgreSQL();
}
