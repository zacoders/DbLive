namespace DbLive.Tool;

/// <summary>
/// A database engine: the value of <c>--provider</c>, and what the tool does in another way for each.
/// </summary>
internal interface IProvider
{
	/// <summary>The value of <c>--provider</c>.</summary>
	string Name { get; }

	/// <summary>
	/// The connection string for the provider, from the value of the environment variable.
	/// </summary>
	/// <exception cref="UsageException">It is not valid. The message has no part of it: a password with <c>;</c> that is not in quotes
	/// ends up in the name of a key, which the errors of the ADO.NET providers show.</exception>
	string ReadConnectionString(string value);

	/// <summary>
	/// Checks that the connection string names a database. Without a name the server chooses one, <c>master</c> for <c>sa</c> and
	/// <c>postgres</c> for the user <c>postgres</c>, and a deployment there succeeds.
	/// </summary>
	/// <param name="connectionString">A result of <see cref="ReadConnectionString"/>.</param>
	/// <exception cref="UsageException">It names no database.</exception>
	void CheckDatabaseName(string connectionString);

	/// <summary>The connection string with the name of a new test database, as the fixture builder of the provider makes it.</summary>
	string ToTestDatabase(string connectionString);

	DbLiveBuilder AddTo(DbLiveBuilder builder);
}
