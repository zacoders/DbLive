namespace DbLive.MSSQL.Tests;

/// <summary>
/// Msg 266 that only a SQL test gets (1009): the code under test rolled back the transaction of DbLive, and the count went from 1 to 0. The
/// counts are only in the text. The texts are those of <c>sys.messages</c> of SQL Server 2025.
/// </summary>
public class MsSqlDATransactionCountErrorTests
{
	private const string Text = "Transaction count after EXECUTE indicates a mismatching number of BEGIN and COMMIT statements. ";

	[Theory]
	[InlineData(Text + "Previous count = 1, current count = 0.", true)]
	[InlineData("Die Transaktionsanzahl nach EXECUTE deutet auf eine nicht übereinstimmende Anzahl von BEGIN- und COMMIT-Anweisungen hin. Vorherige Anzahl = 1, aktuelle Anzahl = 0.", true)]
	[InlineData("EXECUTE 後のトランザクション数は、BEGIN ステートメントと COMMIT ステートメントの数が一致していないことを示しています。以前の数 = 1、現在の数 = 0。", true)]
	// the application gets these too.
	[InlineData(Text + "Previous count = 1, current count = 2.", false)]
	[InlineData(Text + "Previous count = 2, current count = 1.", false)]
	[InlineData(Text + "Previous count = 2, current count = 0.", false)]
	[InlineData(Text + "Previous count = 0, current count = 1.", false)]
	[InlineData("", false)]
	public void Count_that_went_down_from_the_transaction_of_DbLive_is_an_error_of_the_test(string message, bool expected)
	{
		Assert.Equal(expected, MsSqlDA.IsTransactionCountErrorOfTest(266, message, tranCount: 1));
		Assert.False(MsSqlDA.IsTransactionCountErrorOfTest(50000, message, tranCount: 1));
		// without a transaction of DbLive the count of the script is the one of the application.
		Assert.False(MsSqlDA.IsTransactionCountErrorOfTest(266, message, tranCount: null));
	}
}
