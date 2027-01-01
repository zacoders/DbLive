using DbLive.MSSQL;
using Microsoft.Data.SqlClient;

namespace DbLive.Tool;

internal sealed class MsSqlProvider : IProvider
{
	public string Name => "mssql";

	public string ReadConnectionString(string value)
	{
		try
		{
			return new SqlConnectionStringBuilder(value).ConnectionString;
		}
		catch (Exception ex) when (ex is ArgumentException or FormatException)
		{
			throw new UsageException(
				$"{CommandLineTool.ConnectionVariable} is not a valid connection string of SQL Server: a key is not known, or a value is wrong. "
				+ "The form is Server=...;Database=...;User ID=...;Password=...;TrustServerCertificate=True. "
				+ "A value with a semicolon or a quote stands in quotes: Password=\"...\". The string is not shown here, because it has the password."
			);
		}
	}

	public void CheckDatabaseName(string connectionString)
	{
		if (!string.IsNullOrWhiteSpace(new SqlConnectionStringBuilder(connectionString).InitialCatalog)) return;

		throw new UsageException(
			$"{CommandLineTool.ConnectionVariable} does not name the database to deploy to. "
			+ "Add it to the connection string: Server=...;Database=...;User ID=...;Password=..."
		);
	}

	public string ToTestDatabase(string connectionString) => connectionString.SetRandomMsSqlDatabaseName();

	public DbLiveBuilder AddTo(DbLiveBuilder builder) => builder.SqlServer();
}
