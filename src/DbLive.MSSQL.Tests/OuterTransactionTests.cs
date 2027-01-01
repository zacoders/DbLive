using Microsoft.Data.SqlClient;
using System.Transactions;

namespace DbLive.MSSQL.Tests;

/// <summary>
/// Without the check the deployment failed with "Implicit distributed transactions have not been enabled", which does not name the cause
/// (0099-23, verified).
/// </summary>
public class OuterTransactionTests(SqlServerIntegrationFixture fixture, ITestOutputHelper output)
	: SqlServerDbTests(fixture, output)
{
	[Fact]
	public async Task Deployment_in_a_transaction_of_the_application_fails_and_the_transaction_stays_usable()
	{
		using TempProject project = new TempProject()
			.AddFile("settings.json", """{ "TransactionIsolationLevel": "Serializable" }""")
			.AddFile("Migrations/001.migration.sql", "create table t1 ( id int not null );");
		await using DbLiveBuilder builder = CreateBuilder(project);

		// Serializable as in the settings: otherwise a scope of DbLive would fail on the different level, without the check too.
		using (TransactionScope scope = TransactionScopeManager.Create(TranIsolationLevel.Serializable, TimeSpan.FromMinutes(1)))
		{
			_ = await ExecuteAsync("create table app ( id int not null );");

			NotSupportedException ex = await Assert.ThrowsAsync<NotSupportedException>(
				() => builder.CreateDeployer().DeployAsync(DeployParameters.Default)
			);
			Assert.StartsWith("DeployAsync was called inside a transaction of the calling code", ex.Message);

			scope.Complete();
		}

		// the table of the application is committed, and DbLive created nothing.
		Assert.Equal("dbo.app", await ExecuteAsync(
			"select string_agg(schema_name(schema_id) + '.' + name, ',') from sys.tables"
		));
	}

	private async Task<object?> ExecuteAsync(string sql)
	{
		await using SqlConnection cnn = new(DbCnnString);
		await cnn.OpenAsync();
		await using SqlCommand cmd = new(sql, cnn);
		return await cmd.ExecuteScalarAsync();
	}
}
