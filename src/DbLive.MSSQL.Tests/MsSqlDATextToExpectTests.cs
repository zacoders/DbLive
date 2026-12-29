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
	[InlineData(547, "FK_Self", """The INSERT statement conflicted with the FOREIGN KEY SAME TABLE constraint "FK_Self". The conflict occurred in database "DbLive--1f0c", table "dbo.T", column 'Id'.""")]
	// 1020: an apostrophe is not the quote before the name, and each language has its own quotes.
	[InlineData(547, "CK_A", """L'instruction INSERT est en conflit avec la contrainte CHECK "CK_A". Le conflit s'est produit dans la base de données "DbLive--1f0c", table "dbo.T", column 'N'.""")]
	[InlineData(547, "CK_A", """L'istruzione INSERT è in conflitto con il vincolo CHECK "CK_A". Il conflitto si è verificato nella tabella "dbo.T", column 'N' del database "DbLive--1f0c".""")]
	[InlineData(2627, "PK_T", "Violation de la contrainte PRIMARY KEY « PK_T ». Impossible d'insérer une clé en double dans l'objet « dbo.T ». Valeur de clé dupliquée : (1).")]
	[InlineData(2627, "PK_T", "Violazione del vincolo PRIMARY KEY 'PK_T'. Non è possibile inserire la chiave duplicata nell'oggetto 'dbo.T'. Valore della chiave duplicata: (1).")]
	[InlineData(547, "CK_A", "A(z) INSERT utasítás ütközést eredményezett a(z) „CK_A” CHECK megkötéssel. Az ütközés előfordulásának helye: „DbLive--1f0c” adatbázis, „dbo.T”, column 'N' tábla.")]
	[InlineData(2627, "PK_T", "Нарушено \"PK_T\" ограничения PRIMARY KEY. Не удается вставить повторяющийся ключ в объект \"dbo.T\". Повторяющееся значение ключа: (1).")]
	[InlineData(2627, "PK_T", "制約 'PK_T' の PRIMARY KEY 違反。オブジェクト 'dbo.T' には重複するキーを挿入できません。重複するキーの値は (1) です。")]
	[InlineData(547, "CK_A", """INSERT 语句与 CHECK 约束"CK_A"冲突。该冲突发生于数据库"DbLive--1f0c"，表"dbo.T", column 'N'。""")]
	[InlineData(2627, "PK_T", "违反了 PRIMARY KEY 约束“PK_T”。不能在对象“dbo.T”中插入重复键。重复键值为 (1)。")]
	// no quotes around the name, but around the column: the sentence with the name, not the column.
	[InlineData(547, "Příkaz INSERT způsobil konflikt s omezením CHECK s názvem CK_A", "Příkaz INSERT způsobil konflikt s omezením CHECK s názvem CK_A. Ke konfliktu došlo v databázi DbLive--1f0c, tabulce dbo.T, , column 'N'.")]
	[InlineData(547, "Setningen INSERT er i konflikt med begrensningen CK__G__N__", "Setningen INSERT er i konflikt med begrensningen CK__G__N__5165187F i CHECK. Konflikten oppstod i databasen DbLive--1f0c, tabell dbo.G , column 'N'.")]
	[InlineData(2627, "Överträdelse av PRIMARY KEY begränsning PK_T", "Överträdelse av PRIMARY KEY begränsning PK_T. Det går inte att infoga dubblettnyckel i objektet dbo.T. Dubblettnyckelvärdet är (1).")]
	[InlineData(2627, "Er is een schending van de PRIMARY KEY-beperking PK__#", "Er is een schending van de PRIMARY KEY-beperking PK__#B0A3378__3214EC07151E2065 opgetreden. Kan geen dubbele sleutel invoegen in het object dbo.@t. De dubbele sleutelwaarde is (1).")]
	// SQL Server names a constraint without a name in the script, with another number in every database.
	[InlineData(547, "CK__t__Name__", """The INSERT statement conflicted with the CHECK constraint "CK__t__Name__4BAC3F29". The conflict occurred in database "DbLive--1f0c", table "dbo.t", column 'Name'.""")]
	[InlineData(2627, "PK__t__", "Violation of PRIMARY KEY constraint 'PK__t__3214EC073C3D6219'. Cannot insert duplicate key in object 'dbo.t'. The duplicate key value is (1).")]
	// 1020: a table variable has a number for a name, another one in every run. The one of a temporary table comes after its name.
	[InlineData(2627, "PK__#", "Violation of PRIMARY KEY constraint 'PK__#A2DC6CD__3214EC07954F3F76'. Cannot insert duplicate key in object 'dbo.@t'. The duplicate key value is (1).")]
	[InlineData(547, "CK__#", """The INSERT statement conflicted with the CHECK constraint "CK__#A6ACFDB8__Id__A7A121F1". The conflict occurred in database "tempdb", table "@t".""")]
	[InlineData(2627, "PK__#orders___", "Violation of PRIMARY KEY constraint 'PK__#orders___3214EC07230A0CD8'. Cannot insert duplicate key in object 'dbo.#orders_of_day'. The duplicate key value is (1).")]
	[InlineData(2628, "String or binary data would be truncated in table 'tempdb.dbo.#", "String or binary data would be truncated in table 'tempdb.dbo.#B312D49D', column 'N'. Truncated value: 'abc'.")]
	[InlineData(2628, "String or binary data would be truncated in table 'tempdb.dbo.#orders_of_day", "String or binary data would be truncated in table 'tempdb.dbo.#orders_of_day______________________________________________________________________________________________________000000000003', column 'S'. Truncated value: 'abc'.")]
	[InlineData(2628, "Tekenreeks of binaire gegevens worden afgekapt in de tabel tempdb.dbo.#t", "Tekenreeks of binaire gegevens worden afgekapt in de tabel tempdb.dbo.#t__________________________________________________________________________________________________________________000000000003, kolom S. Afgekapte waarde: abc.")]
	[InlineData(2628, "String or binary data would be truncated in table 'tempdb.dbo.##g', column 'N'. Truncated value: 'abc'.", "String or binary data would be truncated in table 'tempdb.dbo.##g', column 'N'. Truncated value: 'abc'.")]
	[InlineData(50001, "Order #12345678 is closed.", "Order #12345678 is closed.")]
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
