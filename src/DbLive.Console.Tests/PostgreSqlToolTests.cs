using Npgsql;
using Testcontainers.PostgreSql;

namespace DbLive.Tool.Tests;

public sealed class PostgreSqlServer : IAsyncLifetime
{
	private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:19")
		.WithName("DbLive.Console.Tests.PostgreSQL")
		.Build();

	public string ConnectionString => _container.GetConnectionString();

	public async ValueTask InitializeAsync() => await _container.StartAsync();

	public ValueTask DisposeAsync() => _container.DisposeAsync();
}

public sealed class PostgreSqlToolTests(PostgreSqlServer server) : CommandLineToolDbTests, IClassFixture<PostgreSqlServer>
{
	private protected override string Provider => "postgresql";

	private protected override string ConnectionString => With(builder => builder.Database = DbName);

	private protected override string WithoutDatabase => With(builder => builder.Remove("Database"));

	private protected override string Password => new NpgsqlConnectionStringBuilder(server.ConnectionString).Password!;

	private protected override string UnreachableServer => With(builder => builder.Port = 1);

	private protected override string WithPassword(string password) => With(builder => builder.Password = password);

	private protected override Task<string[]> GetDatabasesAsync() =>
		QueryAsync(server.ConnectionString, "select datname::text from pg_database");

	private protected override Task<string[]> GetPersonColumnsAsync() =>
		QueryAsync(ConnectionString, "select column_name::text from information_schema.columns where table_name = 'person' order by ordinal_position");

	[Fact]
	public async Task Uri_with_percent_encoded_characters_deploys_and_tests()
	{
		_ = await QueryAsync(server.ConnectionString, "create role \"us@er\" login createdb password 'p@s:s/?#%1'");
		NpgsqlConnectionStringBuilder address = new(server.ConnectionString);
		string uri = $"postgresql+psycopg://us%40er:p%40s%3As%2F%3F%23%251@{address.Host}:{address.Port}/{DbName}?sslmode=prefer&connect_timeout=30";

		// with the line break of a secret that a shell wrote.
		Assert.Equal(0, (await RunWithConnectionAsync($"{uri}\n", "deploy", "--create-db")).ExitCode);
		Assert.Equal(["id", "old_name"], await GetPersonColumnsAsync());
		Assert.Equal(0, (await RunWithConnectionAsync(uri, "test")).ExitCode);
	}

	[Theory]
	[InlineData("Host=h", GssEncryptionMode.Disable)]
	[InlineData("postgresql://h", GssEncryptionMode.Disable)]
	[InlineData("Host=h;GSS Encryption Mode=Prefer", GssEncryptionMode.Prefer)]
	public void Kerberos_encryption_is_off_unless_the_connection_string_sets_it(string value, GssEncryptionMode expected)
	{
		Assert.Equal(expected, new NpgsqlConnectionStringBuilder(new PostgreSqlProvider().ReadConnectionString(value)).GssEncryptionMode);
	}

	private string With(Action<NpgsqlConnectionStringBuilder> change)
	{
		NpgsqlConnectionStringBuilder builder = new(server.ConnectionString);
		change(builder);
		return builder.ConnectionString;
	}

	private static async Task<string[]> QueryAsync(string connectionString, string sql)
	{
		await using NpgsqlConnection connection = new(connectionString);
		await connection.OpenAsync();
		await using NpgsqlCommand command = new(sql, connection);
		await using NpgsqlDataReader reader = await command.ExecuteReaderAsync();

		List<string> values = [];
		while (await reader.ReadAsync()) values.Add(reader.GetString(0));
		return [.. values];
	}
}
