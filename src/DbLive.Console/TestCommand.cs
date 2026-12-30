using DbLive.Testing;

namespace DbLive.Tool;

/// <summary>
/// <c>test</c>: what <c>dotnet test</c> of a DbLive project does. The SQL tests, those of the migrations included, as <c>[SqlFact]</c>
/// runs them, then the deployment test, as <c>[SqlDeployFact]</c>. In new databases on the server of the connection string, which it drops.
/// </summary>
internal sealed class TestCommand(ToolProject project, TextWriter output)
{
	private const string DeploymentTestName = "The deployment test";

	private readonly FolderFixtureBuilder _fixtureBuilder = new(project);
	private readonly List<string> _failedTests = [];
	private int _passedCount;
	private bool _dropFailed;

	public async Task<int> RunAsync()
	{
		if (!await RunSqlTestsAsync().ConfigureAwait(false))
		{
			// the deployment test deploys the same project first, and would fail with the same error.
			await output.WriteLineAsync("No test ran: neither the SQL tests nor the deployment test.").ConfigureAwait(false);
			return ExitCode.Failed;
		}

		bool deploymentTestPassed = await RunDeploymentTestAsync().ConfigureAwait(false);

		await output.WriteLineAsync().ConfigureAwait(false);
		await output.WriteLineAsync($"SQL tests: {_passedCount} passed, {_failedTests.Count} failed. {DeploymentTestName}: {(deploymentTestPassed ? "passed" : "failed")}.").ConfigureAwait(false);

		return deploymentTestPassed && _failedTests.Count == 0 && !_dropFailed ? ExitCode.Success : ExitCode.Failed;
	}

	/// <returns>False when the project was not deployed, so no test ran.</returns>
	private async Task<bool> RunSqlTestsAsync()
	{
		await output.WriteLineAsync("Deploying the project to a new test database.").ConfigureAwait(false);

		IReadOnlyList<string> tests;
		DbLiveTestDatabase database;

		try
		{
			tests = await GetSqlTestsAsync().ConfigureAwait(false);
			database = await DbLiveTestDatabase.DeployAsync(_fixtureBuilder, dropDatabaseOnDispose: true).ConfigureAwait(false);
		}
		catch (Exception ex)
		{
			await WriteFailedAsync("The deployment to the test database", [ErrorText.Of(ex)]).ConfigureAwait(false);
			return false;
		}

		foreach (string test in tests)
		{
			await RunSqlTestAsync(database.Tester, test).ConfigureAwait(false);
		}

		try
		{
			await database.DisposeAsync().ConfigureAwait(false);
		}
		catch (Exception ex)
		{
			_dropFailed = true;
			await WriteFailedAsync("The drop of the test database", [ErrorText.Of(ex)]).ConfigureAwait(false);
		}

		return true;
	}

	private async Task<IReadOnlyList<string>> GetSqlTestsAsync()
	{
		DbLiveBuilder builder = await _fixtureBuilder.GetBuilderAsync().ConfigureAwait(false);

		await using (builder.ConfigureAwait(false))
		{
			return await DbLiveSqlTests.GetPathsAsync(builder).ConfigureAwait(false);
		}
	}

	private async Task RunSqlTestAsync(IDbLiveTester tester, string test)
	{
		List<string> lines = [];
		bool passed = false;

		try
		{
			// the lines have the reason of a failure too.
			passed = (await tester.RunTestAsync(lines.Add, test).ConfigureAwait(false)).IsSuccess;
		}
		catch (Exception ex)
		{
			lines.Add(ErrorText.Of(ex));
		}

		if (passed)
		{
			_passedCount++;
			await output.WriteLineAsync($"PASSED: {test}").ConfigureAwait(false);
			return;
		}

		_failedTests.Add(test);
		await WriteFailedAsync(test, lines).ConfigureAwait(false);
	}

	private async Task<bool> RunDeploymentTestAsync()
	{
		await output.WriteLineAsync("Running the deployment test: the release, the breaking phase, the breaking phase again.").ConfigureAwait(false);

		List<string> log = [];

		try
		{
			await DbLiveDeploymentTest.RunAsync(_fixtureBuilder, log.Add, dropDatabaseOnComplete: true).ConfigureAwait(false);
		}
		// the same tests failed above, with their reasons.
		catch (UnitTestsFailedException ex) when (ex.FailedTests.All(_failedTests.Contains))
		{
			await WriteFailedAsync(DeploymentTestName, [
				$"{ex.Message} Correct them first: why they failed is above.",
				.. log.Where(line => line.StartsWith(DbLiveDeploymentTest.NotDroppedMessage, StringComparison.Ordinal))
			]).ConfigureAwait(false);
			return false;
		}
		catch (Exception ex)
		{
			// the log says which of the three deployments failed, and why a SQL test failed that passed above.
			await WriteFailedAsync(DeploymentTestName, [.. log, ErrorText.Of(ex)]).ConfigureAwait(false);
			return false;
		}

		await output.WriteLineAsync($"PASSED: {DeploymentTestName}").ConfigureAwait(false);
		return true;
	}

	/// <summary>The reason is indented, so that a line that starts with PASSED or FAILED is always a result.</summary>
	private async Task WriteFailedAsync(string name, IEnumerable<string> reason)
	{
		await output.WriteLineAsync($"FAILED: {name}").ConfigureAwait(false);

		foreach (string line in reason.SelectMany(text => text.TrimEnd().ReplaceLineEndings("\n").Split('\n')))
		{
			await output.WriteLineAsync($"  {line}".TrimEnd()).ConfigureAwait(false);
		}
	}
}
