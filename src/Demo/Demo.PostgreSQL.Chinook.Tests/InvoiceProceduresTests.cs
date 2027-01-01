using Npgsql;

namespace Demo.PostgreSQL.Chinook.Tests;

/// <summary>
/// Calls a deployed procedure from C#, as the data access code of an application does. A test class of its own, so a database of its
/// own: nothing rolls these tests back, and the SQL tests of <see cref="SqlTests"/> must not see what they change.
/// </summary>
public class InvoiceProceduresTests(MySqlTestFixture _fixture)
	: IClassFixture<MySqlTestFixture>
{
	[Fact]
	public async Task Changed_quantity_changes_the_total_of_the_invoice()
	{
		CancellationToken cancellation = TestContext.Current.CancellationToken;

		await using NpgsqlConnection cnn = new(_fixture.ConnectionString);
		await cnn.OpenAsync(cancellation);

		// the invoice 1 has the lines 1 and 2, one track for 0.99 each.
		await using NpgsqlCommand changeQuantity = new("call change_quantity(@invoice_line_id, @quantity)", cnn);
		_ = changeQuantity.Parameters.AddWithValue("invoice_line_id", 1);
		_ = changeQuantity.Parameters.AddWithValue("quantity", 3);
		_ = await changeQuantity.ExecuteNonQueryAsync(cancellation);

		await using NpgsqlCommand getTotal = new("select total from invoice where invoice_id = 1", cnn);

		Assert.Equal(3.96m, await getTotal.ExecuteScalarAsync(cancellation));
	}
}
