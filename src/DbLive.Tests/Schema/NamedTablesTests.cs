namespace DbLive.Tests.Schema;

public class NamedTablesTests
{
	private static readonly SchemaObject[] Objects =
	[
		new(SchemaObjectType.Schema, "dbo", ""),
		Table("dbo.Department"),
		Column("dbo.Department", "Id", "int not null"),
		Table("dbo.Person"),
		Column("dbo.Person", "Id", "int identity(1, 1) not null"),
		Column("dbo.Person", "Name", "nvarchar(50) not null"),
		new(SchemaObjectType.PrimaryKey, "dbo.Person.PK_Person", "primary key (Id)", "dbo.Person"),
		// SQL Server: a named constraint, and one that the server named.
		new(SchemaObjectType.ForeignKey, "dbo.Person.FK_Person_Department", "(DepartmentId) references dbo.Department (Id)", "dbo.Person"),
		new(SchemaObjectType.CheckConstraint, "dbo.Person check ([Age]>(0))", "check ([Age]>(0))", "dbo.Person"),
		Table("sales.Order"),
		// PostgreSQL has the type in the definition.
		new(SchemaObjectType.ForeignKey, "sales.Order.order_person_fkey", "FOREIGN KEY (person_id) REFERENCES person(id)", "sales.Order")
	];

	[Fact]
	public void Columns_foreign_keys_and_checks_of_the_named_table()
	{
		Assert.Equal(
			Lines(
				"The tables it names:",
				"dbo.Person",
				"  Id int identity(1, 1) not null",
				"  Name nvarchar(50) not null",
				"  constraint FK_Person_Department foreign key (DepartmentId) references dbo.Department (Id)",
				"  check ([Age]>(0))"
			),
			Describe("insert into dbo.Person (PersonId) values (1);")
		);
	}

	[Theory]
	[InlineData("insert into Person (Id) values (1)")]
	[InlineData("insert into DBO.PERSON(Id) values (1)")]
	[InlineData("insert into [dbo].[Person] (Id) values (1)")]
	[InlineData("insert into \"dbo\" . \"Person\" (Id) values (1)")]
	public void Table_is_found_with_and_without_its_schema_and_quotes_ignoring_case(string sql)
	{
		Assert.StartsWith(Lines("The tables it names:", "dbo.Person", ""), Describe(sql));
	}

	[Fact]
	public void Tables_are_in_the_order_of_the_script()
	{
		string text = Describe("insert into sales.[Order] (Id) values (1); insert into dbo.Department (Id) values (1);");

		Assert.Equal(
			Lines(
				"The tables it names:",
				"sales.Order",
				"  constraint order_person_fkey FOREIGN KEY (person_id) REFERENCES person(id)",
				"dbo.Department",
				"  Id int not null"
			),
			text
		);
	}

	[Theory]
	[InlineData("insert into dbo.Persons (Id) values (1)")]
	[InlineData("insert into dbo.OldPerson (Id) values (1)")]
	[InlineData("insert into hr.Person (Id) values (1)")]
	[InlineData("")]
	public void No_named_table_lists_the_names_of_all(string sql)
	{
		Assert.Equal("It names no table that exists. The tables: dbo.Department, dbo.Person, sales.Order", Describe(sql));
	}

	[Fact]
	public void Database_without_tables()
	{
		Assert.Equal("The database has no tables yet.", NamedTables.Describe(new SchemaSnapshot([]), "insert into dbo.Person"));
	}

	[Fact]
	public void Long_lists_are_cut()
	{
		SchemaSnapshot snapshot = new(Enumerable.Range(100, 60).Select(i => Table($"dbo.T{i}")));

		string named = NamedTables.Describe(snapshot, string.Join(' ', Enumerable.Range(100, 12).Select(i => $"T{i}")));
		string all = NamedTables.Describe(snapshot, "");

		Assert.EndsWith(Lines("dbo.T109", "and dbo.T110, dbo.T111"), named);
		Assert.EndsWith("dbo.T149, ...", all);
	}

	private static string Describe(string sql) => NamedTables.Describe(new SchemaSnapshot(Objects), sql);

	private static string Lines(params string[] lines) => string.Join(Environment.NewLine, lines);

	private static SchemaObject Table(string name) => new(SchemaObjectType.Table, name, "", name[..name.IndexOf('.')]);

	private static SchemaObject Column(string table, string name, string definition) => new(SchemaObjectType.Column, $"{table}.{name}", definition, table);
}
