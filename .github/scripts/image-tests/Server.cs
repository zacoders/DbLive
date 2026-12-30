/// <summary>
/// A database server in Docker, in a network with the tool, which reaches it by the name of the container.
/// </summary>
/// <param name="Provider">The value of --provider.</param>
/// <param name="Query">The command in the container that writes the names of the databases, one on a line. It fails until the server
/// takes connections.</param>
/// <param name="ConnectionString">For the tool, from the password and the database.</param>
sealed record Server(string Image, string Network, string Container, string Provider, string[] StartArguments, string[] Query,
	Func<string, string, string> ConnectionString, string Password, string Database)
{
	// every password has the word Secret: Checks looks for it in the output of the tool.
	const string ServerPassword = "The-Secret-1";

	/// <summary>With a URI, the form of the connection string that a project outside .NET has.</summary>
	public static Server PostgreSql(string image, string network) => new(image, network, $"{network}-postgresql", "postgresql",
		StartArguments: ["-e", $"POSTGRES_PASSWORD={ServerPassword}", "postgres:19"],
		// over TCP: while the container initializes, the server listens only on its socket.
		Query: ["psql", "-h", "127.0.0.1", "-U", "postgres", "-At", "-c", "select datname from pg_database order by datname"],
		ConnectionString: (password, database) => $"postgresql://postgres:{password}@{network}-postgresql:5432/{database}",
		ServerPassword, Database: "demo");

	public static Server MsSql(string image, string network) => new(image, network, $"{network}-mssql", "mssql",
		StartArguments: ["-e", "ACCEPT_EULA=Y", "-e", $"MSSQL_SA_PASSWORD={ServerPassword}", "mcr.microsoft.com/mssql/server:2025-latest"],
		Query: ["/opt/mssql-tools18/bin/sqlcmd", "-C", "-b", "-S", "localhost", "-U", "sa", "-P", ServerPassword, "-h", "-1", "-W",
			"-Q", "set nocount on; select name from sys.databases order by name"],
		ConnectionString: (password, database) => $"Server={network}-mssql;Database={database};User ID=sa;Password={password};TrustServerCertificate=True",
		ServerPassword, Database: "demo");

	public Server WithPassword(string password) => this with { Password = password };

	public Server WithDatabase(string database) => this with { Database = database };

	public void Start()
	{
		Docker.Run(["run", "--detach", "--network", Network, "--name", Container, .. StartArguments]).ThrowIfFailed();

		DateTime deadline = DateTime.UtcNow.AddMinutes(2);
		while (QueryDatabases() is { ExitCode: not 0 } query)
		{
			if (DateTime.UtcNow > deadline)
				query.ThrowIfFailed();
			Thread.Sleep(500);
		}
	}

	public string[] Databases() => QueryDatabases().ThrowIfFailed().Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

	/// <summary>The tool in a container of its own, with the scripts mounted read-only at /scripts.</summary>
	public CommandResult RunTool(string scripts, params string[] arguments) => Docker.Run(
		new Dictionary<string, string> { ["DBLIVE_CONNECTION"] = ConnectionString(Password, Database) },
		["run", "--rm", "--network", Network, "--volume", $"{scripts}:/scripts:ro", "--env", "DBLIVE_CONNECTION", Image, .. arguments, "--provider", Provider]);

	CommandResult QueryDatabases() => Docker.Run(["exec", Container, .. Query]);
}
