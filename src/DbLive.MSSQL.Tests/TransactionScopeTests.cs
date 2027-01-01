using Microsoft.Data.SqlClient;
using System.Transactions;

namespace DbLive.MSSQL.Tests;


public class TransactionScopeTests(SqlServerIntegrationFixture _fixture)
{
	[Fact]
	public async Task Test1()
	{
		using TransactionScope transactionScope = TransactionScopeManager.Create();

		SqlConnection cnn1 = new(_fixture.MasterDbConnectionString);
		await cnn1.OpenAsync();
		await cnn1.CloseAsync();

		SqlConnection cnn2 = new(_fixture.MasterDbConnectionString);
		await cnn2.OpenAsync();
		await cnn2.CloseAsync();

		transactionScope.Complete();
	}
}