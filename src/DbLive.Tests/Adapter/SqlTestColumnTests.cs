namespace DbLive.Tests.Adapter;

public class SqlTestColumnTests
{
	[Theory]
	[InlineData("select 'rows' as assert;")]
	[InlineData("select assert = 'rows';")]
	[InlineData("select 'rows' as [assert];")]
	[InlineData("SELECT 'rows' \"Assert\"")]
	[InlineData("select 'error' as expect, 'PK_Users' as message;")]
	// only the result sets tell that it is not a test.
	[InlineData("-- what the callers expect\nselect 1;")]
	public void CanBeIn_ScriptWithTheWord(string sql)
	{
		Assert.True(SqlTestColumn.CanBeIn(sql));
	}

	[Theory]
	[InlineData("")]
	[InlineData("create or alter procedure dbo.GetUser as select 1 as x;")]
	[InlineData("select expected, assertion, assert_type, unexpected from dbo.T;")]
	public void CanBeIn_ScriptWithoutTheWord(string sql)
	{
		Assert.False(SqlTestColumn.CanBeIn(sql));
	}

	[Theory]
	[InlineData("assert", true)]
	[InlineData("Assert", true)]
	[InlineData("EXPECT", true)]
	[InlineData("", false)]
	[InlineData("?column?", false)]
	[InlineData("assert_type", false)]
	[InlineData("expected", false)]
	public void IsName(string columnName, bool expected)
	{
		Assert.Equal(expected, SqlTestColumn.IsName(columnName));
	}
}
