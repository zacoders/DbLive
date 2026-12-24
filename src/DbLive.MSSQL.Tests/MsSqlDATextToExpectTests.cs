namespace DbLive.MSSQL.Tests;

/// <summary>
/// The part of the text of an error that a test can state as its expected error: the same in every test database. The texts are those of
/// SQL Server 2025, from a database <c>DbLive--1f0c</c>.
/// </summary>
public class MsSqlDATextToExpectTests
{
	private const string Database = "DbLive--1f0c";

	[Theory]
	[InlineData(547, "CK_Users_Name", """The INSERT statement conflicted with the CHECK constraint "CK_Users_Name". The conflict occurred in database "DbLive--1f0c", table "dbo.Users", column 'Name'.""")]
	[InlineData(547, "FK_P", """The DELETE statement conflicted with the REFERENCE constraint "FK_P". The conflict occurred in database "DbLive--1f0c", table "dbo.Users", column 'PId'.""")]
	[InlineData(547, "CK_Users_Name", """Die INSERT-Anweisung steht in Konflikt mit der CHECK-Einschränkung "CK_Users_Name". Der Konflikt trat in der DbLive--1f0c-Datenbank, Tabelle "dbo.Users", column 'Name' auf.""")]
	[InlineData(2627, "PK_Users", "Violation of PRIMARY KEY constraint 'PK_Users'. Cannot insert duplicate key in object 'dbo.Users'. The duplicate key value is (1).")]
	[InlineData(2601, "IX_Users_Name", "Cannot insert duplicate key row in object 'dbo.Users' with unique index 'IX_Users_Name'. The duplicate key value is (a).")]
	// SQL Server names a constraint without a name in the script, with another number in every database.
	[InlineData(547, "CK__t__Name__", """The INSERT statement conflicted with the CHECK constraint "CK__t__Name__4BAC3F29". The conflict occurred in database "DbLive--1f0c", table "dbo.t", column 'Name'.""")]
	[InlineData(2627, "PK__t__", "Violation of PRIMARY KEY constraint 'PK__t__3214EC073C3D6219'. Cannot insert duplicate key in object 'dbo.t'. The duplicate key value is (1).")]
	[InlineData(515, "Cannot insert the value NULL into column 'Name'", "Cannot insert the value NULL into column 'Name', table 'DbLive--1f0c.dbo.Users'; column does not allow nulls. INSERT fails.")]
	// no constraint: the longest part around the name of the database.
	[InlineData(2628, ".dbo.Users', column 'Name'. Truncated value: '1234567890'.", "String or binary data would be truncated in table 'DbLive--1f0c.dbo.Users', column 'Name'. Truncated value: '1234567890'.")]
	[InlineData(229, "The EXECUTE permission was denied on the object 'Pos', database '", "The EXECUTE permission was denied on the object 'Pos', database 'DbLive--1f0c', schema 'dbo'.")]
	[InlineData(50001, "Id must be positive.", "Id must be positive.")]
	public void Text_is_a_part_of_the_message_without_what_differs_between_databases(int number, string expected, string message)
	{
		string text = MsSqlDA.GetTextToExpect(number, message, Database);

		Assert.Equal(expected, text);
		Assert.Contains(text, message);
		Assert.DoesNotContain(Database, text);
	}
}
