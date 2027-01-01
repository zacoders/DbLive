using DotNet.Testcontainers.Containers;
using Testcontainers.PostgreSql;

namespace DbLive.PostgreSQL.Tests;


public class PostgreSqlFixture : IAsyncLifetime
{
	private static readonly PostgreSqlContainer _dockerContainer
		= new PostgreSqlBuilder("postgres:19")
			.WithName("DbLive.PostgreSQL.Tests")
			//.WithReuse(true)
			.Build();

	public string PostgresDBConnectionString =>
		_postgresDbConnectionString ?? throw new Exception("Connection string is not found or container is not initialized yet.");

	private string? _postgresDbConnectionString;

	public async ValueTask InitializeAsync()
	{
		if (_dockerContainer.State != TestcontainersStates.Running)
		{
			await _dockerContainer.StartAsync().ConfigureAwait(false);
		}
		_postgresDbConnectionString = _dockerContainer.GetConnectionString();
	}

	public async ValueTask DisposeAsync()
	{
		await _dockerContainer.DisposeAsync().AsTask().ConfigureAwait(false);
	}
}