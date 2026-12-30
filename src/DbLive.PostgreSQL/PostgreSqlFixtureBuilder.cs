using System.Reflection;

namespace DbLive.PostgreSQL;

/// <summary>
/// Gives every test fixture a new database with a random name (<c>dblive--&lt;guid&gt;</c>) on a PostgreSQL server you run.
/// </summary>
/// <param name="project">The SQL project assembly.</param>
/// <param name="connectionString">A connection string to the server. The database name in it is replaced, and <c>Include Error Detail=true</c>
/// is added unless the string sets that option: a failed deployment or SQL test shows the detail of the error.</param>
public sealed class PostgreSqlFixtureBuilder(Assembly project, string connectionString) : IDbLiveFixtureBuilder
{
	/// <inheritdoc/>
	public Task<DbLiveBuilder> GetBuilderAsync() =>
		Task.FromResult(new DbLiveBuilder()
			.PostgreSQL()
			.SetDbConnection(WithErrorDetail(connectionString).SetRandomPostgreSqlDatabaseName())
			.SetProject(project));

	/// <inheritdoc/>
	public Assembly GetProjectAssembly() => project;

	/// <summary>
	/// The connection string with <c>Include Error Detail=true</c>, unless it sets the option itself. Without it Npgsql redacts the
	/// <c>DETAIL</c> of an error, often the part that says what to fix: the objects that depend on a dropped table, the key of a duplicate
	/// row, on PostgreSQL 19 why a function was not found. In the string of the test database, not only inside DbLive: the C# tests that
	/// connect with it share the connection pool and the types of the database with DbLive (0099-24).
	/// </summary>
	internal static string WithErrorDetail(string connectionString)
	{
		NpgsqlConnectionStringBuilder builder = new(connectionString);

		// not ContainsKey: it is true for every keyword that Npgsql knows, also one that is not in the string (verified with Npgsql 10.0.1).
		if (builder.ShouldSerialize("Include Error Detail")) return connectionString;

		builder.IncludeErrorDetail = true;
		return builder.ConnectionString;
	}
}
