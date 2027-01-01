using Microsoft.Data.SqlClient;
using Testcontainers.MsSql;

namespace DbLive.Tool.Tests;

public sealed class MsSqlServer : IAsyncLifetime
{
	private readonly MsSqlContainer _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2025-latest")
		.WithName("DbLive.Console.Tests.MSSQL")
		.Build();

	public string ConnectionString => _container.GetConnectionString();

	public async ValueTask InitializeAsync() => await _container.StartAsync();

	public ValueTask DisposeAsync() => _container.DisposeAsync();
}

public sealed class MsSqlToolTests(MsSqlServer server) : CommandLineToolDbTests, IClassFixture<MsSqlServer>
{
	private protected override string Provider => "mssql";

	private protected override string ConnectionString => With(builder => builder.InitialCatalog = DbName);

	private protected override string WithoutDatabase => With(builder => builder.Remove("Initial Catalog"));

	private protected override string Password => new SqlConnectionStringBuilder(server.ConnectionString).Password;

	private protected override string UnreachableServer => With(builder =>
	{
		builder.DataSource = "127.0.0.1,1";
		builder.ConnectTimeout = 3;
		builder.ConnectRetryCount = 0;
	});

	private protected override string WithPassword(string password) => With(builder => builder.Password = password);

	private protected override Task<string[]> GetDatabasesAsync() =>
		QueryAsync(server.ConnectionString, "select name from sys.databases");

	private protected override Task<string[]> GetPersonColumnsAsync() =>
		QueryAsync(ConnectionString, "select name from sys.columns where object_id = object_id('person') order by column_id");

	private string With(Action<SqlConnectionStringBuilder> change)
	{
		SqlConnectionStringBuilder builder = new(server.ConnectionString);
		change(builder);
		return builder.ConnectionString;
	}

	private static async Task<string[]> QueryAsync(string connectionString, string sql)
	{
		await using SqlConnection connection = new(connectionString);
		await connection.OpenAsync();
		await using SqlCommand command = new(sql, connection);
		await using SqlDataReader reader = await command.ExecuteReaderAsync();

		List<string> values = [];
		while (await reader.ReadAsync()) values.Add(reader.GetString(0));
		return [.. values];
	}
}
