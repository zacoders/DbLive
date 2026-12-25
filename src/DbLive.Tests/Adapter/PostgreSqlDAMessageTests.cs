using DbLive.PostgreSQL;
using Npgsql;

namespace DbLive.Tests.Adapter;

public class PostgreSqlDAMessageTests
{
	[Fact]
	public void Error_of_the_server_keeps_its_message()
	{
		PostgresException ex = new("relation \"t1\" does not exist", "ERROR", "ERROR", "42P01");

		Assert.Equal(ex.Message, PostgreSqlDA.GetMessage(ex));
	}

	[Fact]
	public void Error_of_the_server_has_its_hint_after_the_message()
	{
		PostgresException ex = new("cannot drop table t1", "ERROR", "ERROR", "2BP01", detail: "view v1 depends on table t1", hint: "Use CASCADE.");

		Assert.Equal($"{ex.Message}{Environment.NewLine}HINT: Use CASCADE.", PostgreSqlDA.GetMessage(ex));
		Assert.Contains("DETAIL: view v1 depends on table t1", ex.Message);
	}

	[Theory]
	[InlineData("Host=h;Database=d", true)]
	[InlineData("Host=h;Database=d;Include Error Detail=true", true)]
	[InlineData("Host=h;Database=d;Include Error Detail=false", false)]
	[InlineData("Host=h;Database=d;includeerrordetail=False", false)]
	public void Error_detail_is_on_unless_the_connection_string_turns_it_off(string connectionString, bool expected)
	{
		NpgsqlConnectionStringBuilder actual = new(PostgreSqlDA.WithErrorDetail(connectionString));

		Assert.Equal(expected, actual.IncludeErrorDetail);
		Assert.Equal("h", actual.Host);
		Assert.Equal("d", actual.Database);
	}

	[Fact]
	public void Sql_error_has_the_hint_and_the_position_once()
	{
		PostgresException ex = new(
			"function f(integer) does not exist",
			"ERROR",
			"ERROR",
			"42883",
			hint: "No function matches the given name and argument types. You might need to add explicit type casts.",
			position: 8
		);

		string[] lines = PostgreSqlDA.GetSqlError(ex).ReplaceLineEndings("\n").Split('\n');

		Assert.Contains("Hint: No function matches the given name and argument types. You might need to add explicit type casts.", lines);

		// Npgsql writes the position into the message, on a line of its own.
		Assert.Contains("Message: 42883: function f(integer) does not exist", lines);
		Assert.Equal("POSITION: 8", Assert.Single(lines, line => line.Contains("position", StringComparison.OrdinalIgnoreCase)));
	}

	[Fact]
	public void Command_timeout_has_the_cause_from_the_inner_exception()
	{
		// what Npgsql throws on a command timeout.
		NpgsqlException ex = new("Exception while reading from stream", new TimeoutException("Timeout during reading attempt"));

		Assert.Equal(
			$"Exception while reading from stream{Environment.NewLine}Timeout during reading attempt",
			PostgreSqlDA.GetMessage(ex)
		);
	}

	[Fact]
	public void Repeated_messages_of_the_chain_are_written_once()
	{
		NpgsqlException ex = new(
			"Exception while reading from stream",
			new NpgsqlException("Exception while reading from stream", new IOException("Connection reset by peer"))
		);

		Assert.Equal(
			$"Exception while reading from stream{Environment.NewLine}Connection reset by peer",
			PostgreSqlDA.GetMessage(ex)
		);
	}
}
