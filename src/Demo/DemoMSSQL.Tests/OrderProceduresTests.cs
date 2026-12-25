using Microsoft.Data.SqlClient;
using System.Data;

namespace DemoMSSQL.Tests;

/// <summary>
/// Calls the deployed procedures from C#, as the data access code of an application does: the names of the parameters, the names and
/// the types of the columns. A test class of its own, so a database of its own: nothing rolls these tests back, and the SQL tests
/// of <see cref="DBTests"/> must not see their rows.
/// </summary>
public class OrderProceduresTests(MyDbLiveTestingMSSQLFixture _fixture)
	: IClassFixture<MyDbLiveTestingMSSQLFixture>
{
	[Fact]
	public async Task Added_order_is_returned_by_its_status()
	{
		CancellationToken cancellation = TestContext.Current.CancellationToken;

		await using SqlConnection cnn = new(_fixture.ConnectionString);
		await cnn.OpenAsync(cancellation);

		await using SqlCommand addOrder = new("sales.AddOrder", cnn) { CommandType = CommandType.StoredProcedure };
		_ = addOrder.Parameters.AddWithValue("@CustomerId", 101);
		_ = addOrder.Parameters.AddWithValue("@ProductId", 201);
		_ = addOrder.Parameters.AddWithValue("@Quantity", 2);
		_ = addOrder.Parameters.AddWithValue("@PricePerUnit", 9.90m);
		_ = await addOrder.ExecuteNonQueryAsync(cancellation);

		await using SqlCommand getOrders = new("sales.GetOrdersByStatus", cnn) { CommandType = CommandType.StoredProcedure };
		_ = getOrders.Parameters.AddWithValue("@Status", "Pending");
		await using SqlDataReader reader = await getOrders.ExecuteReaderAsync(cancellation);

		Assert.True(await reader.ReadAsync(cancellation));
		Assert.Equal(101, reader.GetInt32(reader.GetOrdinal("CustomerId")));
		Assert.Equal(19.80m, reader.GetDecimal(reader.GetOrdinal("TotalAmount")));
		Assert.False(await reader.ReadAsync(cancellation));
	}
}
