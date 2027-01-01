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
	public async Task Saved_order_is_returned_by_its_status()
	{
		CancellationToken cancellation = TestContext.Current.CancellationToken;

		await using SqlConnection cnn = new(_fixture.ConnectionString);
		await cnn.OpenAsync(cancellation);

		// SQL Server takes the columns of a table-valued parameter by position, not by name: keep the order of the type.
		using DataTable orderItems = new();
		_ = orderItems.Columns.Add("ProductId", typeof(int));
		_ = orderItems.Columns.Add("Quantity", typeof(int));
		_ = orderItems.Columns.Add("PricePerUnit", typeof(decimal));
		_ = orderItems.Columns.Add("TotalPrice", typeof(decimal));
		_ = orderItems.Rows.Add(201, 2, 9.90m, 19.80m);
		_ = orderItems.Rows.Add(202, 1, 5.00m, 5.00m);

		await using SqlCommand saveOrder = new("sales.SaveOrder", cnn) { CommandType = CommandType.StoredProcedure };
		SqlParameter orderId = saveOrder.Parameters.Add("@OrderId", SqlDbType.Int);
		orderId.Direction = ParameterDirection.InputOutput;
		orderId.Value = DBNull.Value; // a new order
		_ = saveOrder.Parameters.AddWithValue("@CustomerId", 101);
		_ = saveOrder.Parameters.AddWithValue("@OrderDate", new DateTime(2026, 1, 1));
		_ = saveOrder.Parameters.AddWithValue("@TotalAmount", 24.80m);
		_ = saveOrder.Parameters.AddWithValue("@Status", "Pending");
		SqlParameter items = saveOrder.Parameters.Add("@OrderItems", SqlDbType.Structured);
		items.TypeName = "sales.SaveOrder_OrderItems";
		items.Value = orderItems;
		_ = await saveOrder.ExecuteNonQueryAsync(cancellation);

		await using SqlCommand getOrders = new("sales.GetOrdersByStatus", cnn) { CommandType = CommandType.StoredProcedure };
		_ = getOrders.Parameters.AddWithValue("@Status", "Pending");
		await using SqlDataReader reader = await getOrders.ExecuteReaderAsync(cancellation);

		Assert.True(await reader.ReadAsync(cancellation));
		Assert.Equal(orderId.Value, reader.GetInt32(reader.GetOrdinal("OrderId")));
		Assert.Equal(101, reader.GetInt32(reader.GetOrdinal("CustomerId")));
		Assert.Equal(24.80m, reader.GetDecimal(reader.GetOrdinal("TotalAmount")));
		Assert.False(await reader.ReadAsync(cancellation));
	}
}
