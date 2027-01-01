#!/usr/bin/env dotnet
// Runs the Docker image of the command-line tool (src/DbLive.Console/Dockerfile) as a project without .NET does: on the demo of each
// provider, mounted read-only, against SQL Server and PostgreSQL in Docker. The tests of the tool itself are in
// src/DbLive.Console.Tests; here is what only the image can break: the files in it, ICU, the user without root permissions, the
// mount, the exit code of the container (task 1042).
//
//   docker build -t dblive:test -f src/DbLive.Console/Dockerfile <folder with amd64/ and arm64/>     ("The Docker image" in Development.md)
//   dotnet run .github/scripts/image-tests.cs -- --image dblive:test
//
// --image <image>   the image to run
//
// Fails (exit code 1) when a check fails. Removes its containers and its network at the end.
//
// This file lists the checks. How they work is in image-tests/:
//   Server.cs    a database server in Docker, and the tool run against it
//   Checks.cs    the results of the checks of one provider
//   Docker.cs

#:include image-tests/Server.cs
#:include image-tests/Checks.cs
#:include image-tests/Docker.cs

string image = args is ["--image", var name]
	? name
	: throw new ArgumentException("Usage: dotnet run .github/scripts/image-tests.cs -- --image <image>");

// the root of the repository: the script may be run from any folder of it.
string? root = Environment.CurrentDirectory;
while (root is not null && !Directory.Exists(Path.Combine(root, ".github")))
	root = Path.GetDirectoryName(root);
string demos = Path.Combine(root ?? throw new InvalidOperationException("Run the script inside the DbLive repository."), "src", "Demo");

string network = $"dblive-image-tests-{Guid.NewGuid():N}";
string temp = Directory.CreateTempSubdirectory(network).FullName;
Server postgreSql = Server.PostgreSql(image, network);
Server msSql = Server.MsSql(image, network);

try
{
	Docker.Run("network", "create", network).ThrowIfFailed();

	// the two servers have nothing in common, so their checks run at the same time.
	Checks[] results = await Task.WhenAll(
		Task.Run(() => CheckUsage(new Checks("Arguments"))),
		Task.Run(() => CheckProvider(new Checks("PostgreSQL"), postgreSql, Path.Combine(demos, "Demo.PostgreSQL.Chinook", "Scripts"))),
		Task.Run(() => CheckProvider(new Checks("SQL Server"), msSql, Path.Combine(demos, "DemoMSSQL", "Scripts"))));

	foreach (Checks checks in results)
		checks.Print();
	return results.Any(checks => checks.Failed) ? 1 : 0;
}
finally
{
	Docker.Run("rm", "--force", "--volumes", postgreSql.Container, msSql.Container);
	Docker.Run("network", "rm", network);
	Directory.Delete(temp, recursive: true);
}

Checks CheckUsage(Checks checks)
{
	checks.Expect("no arguments", exitCode: 2, Docker.Run("run", "--rm", image), "Required command was not provided.");
	checks.Expect("--help", exitCode: 0, Docker.Run("run", "--rm", image, "--help"), "deploy", "test");
	checks.Expect("no connection string", exitCode: 2, Docker.Run("run", "--rm", image, "deploy", "--provider", "postgresql"), "DBLIVE_CONNECTION is not set");
	checks.Expect("no scripts", exitCode: 2, Docker.Run("run", "--rm", "-e", "DBLIVE_CONNECTION=Host=localhost", image, "deploy", "--provider", "postgresql"), "No scripts in /scripts.");
	// as a folder that only its owner may read, on Linux: the folder is of root. A volume has no such permissions on Windows.
	checks.Expect("scripts that the user of the container may not read", exitCode: 2, Docker.Run("run", "--rm", "--tmpfs", "/scripts:mode=0700", "-e", "DBLIVE_CONNECTION=Host=localhost", image, "deploy", "--provider", "postgresql"), "The scripts in /scripts cannot be read:");
	return checks;
}

Checks CheckProvider(Checks checks, Server server, string demo)
{
	server.Start();
	string[] databases = server.Databases();

	// The demo of the provider, with migration tests, breaking scripts and settings files.
	checks.Expect("test", exitCode: 0, server.RunTool(demo, "test"), "PASSED: Migrations/", "PASSED: The deployment test", ", 0 failed. The deployment test: passed.");
	checks.ExpectDatabases("test drops its databases", databases, server.Databases());
	checks.Expect("deploy without the database", exitCode: 1, server.RunTool(demo, "deploy"), "The deployment failed.");
	checks.Expect("deploy --create-db", exitCode: 0, server.RunTool(demo, "deploy", "--create-db"), "Project deploy completed.");
	checks.Expect("deploy --breaking", exitCode: 0, server.RunTool(demo, "deploy", "--breaking"), "Project deploy completed.");
	checks.Expect("deploy again", exitCode: 0, server.RunTool(demo, "deploy"), "Project deploy completed.");
	checks.Expect("a wrong password", exitCode: 1, server.WithPassword("Wrong-Secret-1").RunTool(demo, "deploy"), "The deployment failed.");

	// A project with a failing test, then with an edited migration.
	Server other = server.WithDatabase("other");
	databases = server.Databases();
	string project = Path.Combine(temp, other.Provider);
	Write(project, "Migrations/001.person.sql", "create table person (id int not null);");
	Write(project, "Tests/wrong.sql", "select id from person; select 'has-rows' as assert;");
	checks.Expect("a failing test", exitCode: 1, other.RunTool(project, "test"), "FAILED: Tests/wrong.sql", "SQL tests: 0 passed, 1 failed. The deployment test: failed.");
	checks.ExpectDatabases("a failing test drops its databases", databases, server.Databases());

	checks.Expect("deploy the project", exitCode: 0, other.RunTool(project, "deploy", "--create-db"), "Project deploy completed.");
	Write(project, "Migrations/001.person.sql", "create table person (id int not null); -- edited");
	checks.Expect("an edited migration", exitCode: 1, other.RunTool(project, "deploy"), "Migrations/001.person.sql");
	checks.Expect("deploy --repair-checksums", exitCode: 0, other.RunTool(project, "deploy", "--repair-checksums"), "Project deploy completed.");
	checks.Expect("deploy after the repair", exitCode: 0, other.RunTool(project, "deploy"), "Project deploy completed.");
	return checks;
}

// The user of the container reads the files: a folder of CreateTempSubdirectory is only for its owner on Linux.
void Write(string project, string relativePath, string content)
{
	string path = Path.Combine(project, relativePath);
	Directory.CreateDirectory(Path.GetDirectoryName(path)!);
	File.WriteAllText(path, content);
	if (!OperatingSystem.IsWindows())
		File.SetUnixFileMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
}
