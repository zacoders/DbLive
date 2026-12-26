namespace DbLive.Tests.Adapter;

/// <summary>The texts are those of PostgreSQL 19, from a database <c>dblive--1f0c</c>.</summary>
public class SqlTestErrorTests
{
	[Theory]
	[InlineData("permission denied for database", "permission denied for database dblive--1f0c")]
	[InlineData("must be owner of database", "must be owner of database dblive--1f0c")]
	[InlineData("permission denied to create temporary tables in database \"", "permission denied to create temporary tables in database \"dblive--1f0c\"")]
	[InlineData("orders are closed", "in dblive--1f0c orders are closed")]
	[InlineData("is a copy of the database", "dblive--1f0c is a copy of the database dblive--1f0c")]
	[InlineData("permission denied for table users", "permission denied for table users")]
	[InlineData("", "dblive--1f0c")]
	[InlineData("", "")]
	public void WithoutDatabaseName_IsTheLongestPartAroundTheName(string expected, string message)
	{
		Assert.Equal(expected, SqlTestError.WithoutDatabaseName(message, "dblive--1f0c"));
	}

	[Fact]
	public void WithoutDatabaseName_NoNameOfTheDatabase_IsTheText()
	{
		Assert.Equal("permission denied for table users", SqlTestError.WithoutDatabaseName("permission denied for table users", ""));
	}
}
