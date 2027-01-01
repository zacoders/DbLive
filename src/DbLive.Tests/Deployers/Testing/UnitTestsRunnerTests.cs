using System.Collections.Concurrent;
using Xunit.Sdk;

namespace DbLive.Tests.Deployers.Testing;

public class UnitTestsRunnerTests
{
	private const string FailedInParallel = "FAILED in parallel with other tests, will run again alone: {filePath}. Error Message: {errorMessage}";
	private const string MigrationTestsNotRun = "The tests of the migrations are not run here: {MigrationTestsCount}. Each needs a new database: [SqlFact] runs them.";
	private const string PassedAlone = "Tests that failed in parallel with other tests and passed alone: {PassedAloneCount}. Their errors are in the warnings above.";

	[Fact]
	public async Task RunTest_Simple_Success()
	{
		// Arrange
		MockSet mockSet = new();

		UnitTestsRunner runner = mockSet.CreateUsingMocks<UnitTestsRunner>();

		TestItem testItem1 = new()
		{
			Name = "test1",
			FileData = GetFileData("/tests/test1.sql")
		};

		TestItem testItem2 = new()
		{
			Name = "test2",
			FileData = GetFileData("/tests/test1.sql"),
			SetupFileData = GetFileData("/tests/setup.test.sql")
		};

		mockSet.DbLiveProject.GetTestsAsync().Returns([
			testItem1,
			testItem2
		]);


		mockSet.UnitTestItemRunner.RunTestAsync(Arg.Any<TestItem>())
			.Returns(new TestRunResult() { IsSuccess = true });

		// Act
		await runner.RunAllTestsAsync();

		// Assert
		await mockSet.DbLiveProject.Received().GetTestsAsync();
		await mockSet.UnitTestItemRunner.Received(2).RunTestAsync(Arg.Any<TestItem>());
		mockSet.Logger.DidNotReceive().Information(MigrationTestsNotRun, Arg.Any<int>());
	}

	[Fact]
	public async Task Tests_of_migrations_are_counted_in_the_log_and_not_run()
	{
		MockSet mockSet = new();
		mockSet.DbLiveProject.GetTestsAsync().Returns([]);
		mockSet.DbLiveProject.GetMigrationTestsAsync().Returns([
			new MigrationTestItem
			{
				Version = 7,
				Name = "007.phones.test.sql",
				FileData = GetFileData("Migrations/007.phones.test.sql"),
				SetupFileData = GetFileData("Migrations/007.setup.test.sql")
			}
		]);

		await mockSet.CreateUsingMocks<UnitTestsRunner>().RunAllTestsAsync();

		mockSet.Logger.Received(1).Information(MigrationTestsNotRun, 1);
		await mockSet.UnitTestItemRunner.DidNotReceive().RunTestAsync(Arg.Any<TestItem>());
	}


	[Fact]
	public async Task RunTest()
	{
		// Arrange
		MockSet mockSet = new();

		UnitTestsRunner runner = mockSet.CreateUsingMocks<UnitTestsRunner>();

		TestItem testItem1 = new()
		{
			Name = "test1.sql",
			FileData = GetFileData("Tests/test1.sql")
		};

		TestItem testItem2 = new()
		{
			Name = "test2.sql",
			FileData = GetFileData("Tests/test2.sql"),
			SetupFileData = GetFileData("Tests/setup.test.sql")
		};

		mockSet.DbLiveProject.GetTestsAsync().Returns([
			testItem1,
			testItem2
		]);


		mockSet.UnitTestItemRunner.RunTestAsync(Arg.Any<TestItem>())
			.Returns(new TestRunResult() { IsSuccess = true });

		// Act
		await runner.RunAllTestsAsync();

		// Assert
		await mockSet.DbLiveProject.Received().GetTestsAsync();

		mockSet.Logger.Received(1).Information("PASSED: {filePath}", "Tests/test1.sql");
		mockSet.Logger.Received(1).Information("PASSED: {filePath}", "Tests/test2.sql");

		mockSet.Logger.Received()
			.Information(
				Arg.Is("Tests Run Result> Passed: {PassedCount}, Failed: {FailedCount}."),
				Arg.Is(2), // passed
				Arg.Is(0)  // failed
			);
	}


	[Fact]
	public async Task RunTest_OneTestFailed_RunsAllTests_AndLogsEachResult()
	{
		MockSet mockSet = new();

		mockSet.SettingsAccessor.GetProjectSettingsAsync().Returns(new DbLiveSettings
		{
			NumberOfThreadsForTestsRun = 1
		});

		UnitTestsRunner runner = mockSet.CreateUsingMocks<UnitTestsRunner>();

		TestItem testItem1 = new()
		{
			Name = "test1.sql",
			FileData = GetFileData("Tests/test1.sql")
		};

		TestItem testItem2 = new()
		{
			Name = "test2.sql",
			FileData = GetFileData("Tests/test2.sql"),
			SetupFileData = GetFileData("Tests/setup.test.sql")
		};

		TestItem testItem3 = new()
		{
			Name = "test3.sql",
			FileData = GetFileData("Tests/test3.sql")
		};

		mockSet.DbLiveProject.GetTestsAsync().Returns([testItem1, testItem2, testItem3]);

		mockSet.UnitTestItemRunner.RunTestAsync(Arg.Any<TestItem>())
			.Returns(call =>
			{
				TestItem item = call.Arg<TestItem>();
				return Task.FromResult(new TestRunResult
				{
					IsSuccess = item != testItem2,
					ErrorMessage = item == testItem2 ? "failed" : null
				});
			});

		UnitTestsFailedException ex = await Assert.ThrowsAsync<UnitTestsFailedException>(runner.RunAllTestsAsync);

		Assert.Equal(1, ex.FailedCount);
		Assert.Equal(3, ex.TotalCount);
		Assert.Equal(testItem2.FileData.RelativePath, Assert.Single(ex.FailedTests));
		Assert.Equal("Unit test run failed. Failed test count 1 of 3: 'Tests/test2.sql'.", ex.Message);

		await mockSet.UnitTestItemRunner.Received(3).RunTestAsync(Arg.Any<TestItem>());

		// the log is where a failure is: the tests write nothing to the dblive tables.
		mockSet.Logger.Received(1).Information("PASSED: {filePath}", "Tests/test1.sql");
		mockSet.Logger.Received(1).Error((Exception?)null, "FAILED: {filePath}. Error Message: {errorMessage}", "Tests/test2.sql", "failed");
		mockSet.Logger.Received(1).Information("PASSED: {filePath}", "Tests/test3.sql");

		mockSet.Logger.Received()
			.Information(
				Arg.Is("Tests Run Result> Passed: {PassedCount}, Failed: {FailedCount}."),
				Arg.Is(2), // passed
				Arg.Is(1)  // failed
			);
	}

	[Fact]
	public async Task RunTest_Failed_Test_Keeps_The_Real_Casing_Of_Its_Path()
	{
		MockSet mockSet = new();

		UnitTestsRunner runner = mockSet.CreateUsingMocks<UnitTestsRunner>();

		// the exception shows the path of the file, not the lower-case path that DbLive stores.
		TestItem testItem = new()
		{
			Name = "Select-Order.sql",
			FileData = GetFileData("Tests/Orders/Select-Order.sql")
		};

		mockSet.DbLiveProject.GetTestsAsync().Returns([testItem]);

		mockSet.UnitTestItemRunner.RunTestAsync(Arg.Any<TestItem>())
			.Returns(new TestRunResult { IsSuccess = false, ErrorMessage = "failed" });

		UnitTestsFailedException ex = await Assert.ThrowsAsync<UnitTestsFailedException>(runner.RunAllTestsAsync);

		Assert.Equal(["Tests/Orders/Select-Order.sql"], ex.FailedTests);
	}

	[Fact]
	public async Task RunTest_Tests_With_The_Same_File_Name_Are_Told_Apart_By_Their_Paths()
	{
		MockSet mockSet = new();

		UnitTestsRunner runner = mockSet.CreateUsingMocks<UnitTestsRunner>();

		TestItem orders = new() { Name = "select.sql", FileData = GetFileData("Tests/Orders/select.sql") };
		TestItem users = new() { Name = "select.sql", FileData = GetFileData("Tests/Users/select.sql") };
		TestItem products = new() { Name = "select.sql", FileData = GetFileData("Tests/Products/select.sql") };

		mockSet.DbLiveProject.GetTestsAsync().Returns([users, orders, products]);

		mockSet.UnitTestItemRunner.RunTestAsync(Arg.Any<TestItem>())
			.Returns(call => Task.FromResult(
				call.Arg<TestItem>() == products
					? new TestRunResult { IsSuccess = true }
					: new TestRunResult { IsSuccess = false, ErrorMessage = "failed" }
			));

		UnitTestsFailedException ex = await Assert.ThrowsAsync<UnitTestsFailedException>(runner.RunAllTestsAsync);

		Assert.Equal("Unit test run failed. Failed test count 2 of 3: 'Tests/Orders/select.sql', 'Tests/Users/select.sql'.", ex.Message);

		mockSet.Logger.Received(1).Information("PASSED: {filePath}", "Tests/Products/select.sql");
		mockSet.Logger.Received(1).Error((Exception?)null, "FAILED: {filePath}. Error Message: {errorMessage}", "Tests/Orders/select.sql", "failed");
		mockSet.Logger.Received(1).Error((Exception?)null, "FAILED: {filePath}. Error Message: {errorMessage}", "Tests/Users/select.sql", "failed");
	}

	[Fact]
	public async Task RunTest_Message_Names_The_First_Ten_Failed_Tests()
	{
		MockSet mockSet = new();

		UnitTestsRunner runner = mockSet.CreateUsingMocks<UnitTestsRunner>();

		// t01 ... t12, given in reverse: the message and FailedTests are sorted.
		TestItem[] tests = [.. Enumerable.Range(1, 12).Reverse().Select(i => new TestItem
		{
			Name = $"t{i:00}.sql",
			FileData = GetFileData($"Tests/t{i:00}.sql")
		})];

		mockSet.DbLiveProject.GetTestsAsync().Returns(tests);

		mockSet.UnitTestItemRunner.RunTestAsync(Arg.Any<TestItem>())
			.Returns(new TestRunResult { IsSuccess = false, ErrorMessage = "failed" });

		UnitTestsFailedException ex = await Assert.ThrowsAsync<UnitTestsFailedException>(runner.RunAllTestsAsync);

		Assert.Equal(
			"Unit test run failed. Failed test count 12 of 12: "
			+ "'Tests/t01.sql', 'Tests/t02.sql', 'Tests/t03.sql', 'Tests/t04.sql', 'Tests/t05.sql', "
			+ "'Tests/t06.sql', 'Tests/t07.sql', 'Tests/t08.sql', 'Tests/t09.sql', 'Tests/t10.sql' and 2 more.",
			ex.Message
		);
		Assert.Equal(12, ex.FailedTests.Count);
		Assert.Equal("Tests/t12.sql", ex.FailedTests[^1]);
	}

	[Fact]
	public async Task By_default_the_tests_run_one_at_a_time_in_the_order_of_the_project()
	{
		MockSet mockSet = new();

		UnitTestsRunner runner = mockSet.CreateUsingMocks<UnitTestsRunner>();

		// t2 changes objects: with one thread it keeps its place.
		TestItem[] tests = [.. Enumerable.Range(1, 5).Select(i => new TestItem
		{
			Name = $"t{i}.sql",
			FileData = new FileData { RelativePath = $"Tests/t{i}.sql", Content = i == 2 ? "drop view v;" : "select 1;" }
		})];
		mockSet.DbLiveProject.GetTestsAsync().Returns(tests);

		ConcurrentQueue<TestItem> started = new();
		int running = 0;

		mockSet.UnitTestItemRunner.RunTestAsync(Arg.Any<TestItem>()).Returns(async call =>
		{
			started.Enqueue(call.Arg<TestItem>());
			Assert.Equal(1, Interlocked.Increment(ref running));
			await Task.Delay(20);
			_ = Interlocked.Decrement(ref running);
			return new TestRunResult { IsSuccess = true };
		});

		await runner.RunAllTestsAsync();

		Assert.Equal(tests, started);
	}

	[Fact]
	public async Task Test_that_fails_in_parallel_and_passes_alone_is_passed()
	{
		MockSet mockSet = new();
		mockSet.SettingsAccessor.GetProjectSettingsAsync().Returns(new DbLiveSettings { NumberOfThreadsForTestsRun = 10 });

		UnitTestsRunner runner = mockSet.CreateUsingMocks<UnitTestsRunner>();

		TestItem deadlocked = new() { Name = "a.sql", FileData = GetFileData("Tests/a.sql") };
		TestItem other = new() { Name = "b.sql", FileData = GetFileData("Tests/b.sql") };
		mockSet.DbLiveProject.GetTestsAsync().Returns([deadlocked, other]);

		DbLiveSqlException deadlock = new("deadlocked");
		mockSet.UnitTestItemRunner.RunTestAsync(other).Returns(new TestRunResult { IsSuccess = true });
		mockSet.UnitTestItemRunner.RunTestAsync(deadlocked).Returns(
			new TestRunResult { IsSuccess = false, ErrorMessage = "deadlocked", Exception = deadlock },
			new TestRunResult { IsSuccess = true }
		);

		await runner.RunAllTestsAsync();

		await mockSet.UnitTestItemRunner.Received(2).RunTestAsync(deadlocked);
		await mockSet.UnitTestItemRunner.Received(1).RunTestAsync(other);

		// the first error stays in the log: the deadlock can also be one of the application.
		mockSet.Logger.Received(1).Warning(deadlock, FailedInParallel, "Tests/a.sql", "deadlocked");
		mockSet.Logger.Received(1).Information("PASSED: {filePath}", "Tests/a.sql");
		mockSet.Logger.DidNotReceive().Error(Arg.Any<Exception?>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>());

		mockSet.Logger.Received(1).Information("Tests Run Result> Passed: {PassedCount}, Failed: {FailedCount}.", 2, 0);
		mockSet.Logger.Received(1).Warning(PassedAlone, 1);
	}

	[Fact]
	public async Task Test_that_fails_alone_too_fails_with_the_error_of_its_second_run()
	{
		MockSet mockSet = new();
		mockSet.SettingsAccessor.GetProjectSettingsAsync().Returns(new DbLiveSettings { NumberOfThreadsForTestsRun = 10 });

		UnitTestsRunner runner = mockSet.CreateUsingMocks<UnitTestsRunner>();

		TestItem failed = new() { Name = "a.sql", FileData = GetFileData("Tests/a.sql") };
		TestItem other = new() { Name = "b.sql", FileData = GetFileData("Tests/b.sql") };
		mockSet.DbLiveProject.GetTestsAsync().Returns([failed, other]);

		mockSet.UnitTestItemRunner.RunTestAsync(other).Returns(new TestRunResult { IsSuccess = true });
		mockSet.UnitTestItemRunner.RunTestAsync(failed).Returns(
			new TestRunResult { IsSuccess = false, ErrorMessage = "first" },
			new TestRunResult { IsSuccess = false, ErrorMessage = "second" },
			new TestRunResult { IsSuccess = true }
		);

		UnitTestsFailedException ex = await Assert.ThrowsAsync<UnitTestsFailedException>(runner.RunAllTestsAsync);

		// counted once, and it runs again only once.
		Assert.Equal(1, ex.FailedCount);
		Assert.Equal(2, ex.TotalCount);
		Assert.Equal(["Tests/a.sql"], ex.FailedTests);
		await mockSet.UnitTestItemRunner.Received(2).RunTestAsync(failed);

		mockSet.Logger.Received(1).Warning((Exception?)null, FailedInParallel, "Tests/a.sql", "first");
		mockSet.Logger.Received(1).Error((Exception?)null, "FAILED: {filePath}. Error Message: {errorMessage}", "Tests/a.sql", "second");
		mockSet.Logger.DidNotReceive().Warning(PassedAlone, Arg.Any<int>());
	}

	[Fact]
	public async Task Failed_tests_run_again_after_all_others_one_at_a_time()
	{
		MockSet mockSet = new();
		mockSet.SettingsAccessor.GetProjectSettingsAsync().Returns(new DbLiveSettings { NumberOfThreadsForTestsRun = 10 });

		UnitTestsRunner runner = mockSet.CreateUsingMocks<UnitTestsRunner>();

		TestItem[] tests = [.. Enumerable.Range(1, 6).Select(i => new TestItem
		{
			Name = $"t{i}.sql",
			FileData = GetFileData($"Tests/t{i}.sql")
		})];
		mockSet.DbLiveProject.GetTestsAsync().Returns(tests);

		ConcurrentDictionary<TestItem, int> runs = new();
		ConcurrentQueue<string> secondRuns = new();
		int running = 0;

		mockSet.UnitTestItemRunner.RunTestAsync(Arg.Any<TestItem>()).Returns(async call =>
		{
			TestItem test = call.Arg<TestItem>();
			bool secondRun = runs.AddOrUpdate(test, 1, (_, count) => count + 1) == 2;

			int runningNow = Interlocked.Increment(ref running);
			await Task.Delay(20);

			if (secondRun)
			{
				secondRuns.Enqueue(test.FileData.RelativePath);
				Assert.Equal(1, runningNow);
				Assert.Equal(tests.Length, runs.Count);
			}

			_ = Interlocked.Decrement(ref running);

			// t1, t3 and t5 pass at once.
			return new TestRunResult { IsSuccess = secondRun || Array.IndexOf(tests, test) % 2 == 0, ErrorMessage = "failed" };
		});

		await runner.RunAllTestsAsync();

		Assert.Equal(["Tests/t2.sql", "Tests/t4.sql", "Tests/t6.sql"], secondRuns);
	}

	[Fact]
	public async Task Tests_that_change_objects_never_run_next_to_another_test()
	{
		MockSet mockSet = new();
		mockSet.SettingsAccessor.GetProjectSettingsAsync().Returns(new DbLiveSettings { NumberOfThreadsForTestsRun = 10 });

		UnitTestsRunner runner = mockSet.CreateUsingMocks<UnitTestsRunner>();

		// t2 and t4 change objects in the test, t6 in its setup; t6 fails.
		TestItem[] tests = [.. Enumerable.Range(1, 8).Select(i => new TestItem
		{
			Name = $"t{i}.sql",
			FileData = new FileData { RelativePath = $"Tests/t{i}.sql", Content = i is 2 or 4 ? "drop view v;" : "select 1;" },
			SetupFileData = i == 6 ? new FileData { RelativePath = "Tests/setup.test.sql", Content = "drop view v;" } : null
		})];
		mockSet.DbLiveProject.GetTestsAsync().Returns(tests);

		ConcurrentQueue<string> finished = new();
		int running = 0, maxInParallel = 0;

		mockSet.UnitTestItemRunner.RunTestAsync(Arg.Any<TestItem>()).Returns(async call =>
		{
			TestItem test = call.Arg<TestItem>();
			int before = Interlocked.Increment(ref running);
			await Task.Delay(50);
			int after = Volatile.Read(ref running);

			if (test == tests[1] || test == tests[3] || test == tests[5])
			{
				Assert.Equal((1, 1), (before, after));
			}
			else
			{
				maxInParallel = Math.Max(maxInParallel, after);
			}

			finished.Enqueue(test.FileData.RelativePath);
			_ = Interlocked.Decrement(ref running);
			return new TestRunResult { IsSuccess = test != tests[5], ErrorMessage = "failed" };
		});

		UnitTestsFailedException ex = await Assert.ThrowsAsync<UnitTestsFailedException>(runner.RunAllTestsAsync);

		// it ran alone, so it does not run again.
		Assert.Equal(["Tests/t6.sql"], ex.FailedTests);
		Assert.Equal(8, ex.TotalCount);
		Assert.Equal(["Tests/t2.sql", "Tests/t4.sql", "Tests/t6.sql"], finished.Skip(5));
		Assert.True(maxInParallel > 1);
	}

	[Theory]
	// one thread: the tests did not run in parallel.
	[InlineData(1, 2)]
	// a single test had no other test next to it.
	[InlineData(10, 1)]
	public async Task Test_that_ran_alone_does_not_run_again(int numberOfThreads, int numberOfTests)
	{
		MockSet mockSet = new();

		mockSet.SettingsAccessor.GetProjectSettingsAsync().Returns(new DbLiveSettings
		{
			NumberOfThreadsForTestsRun = numberOfThreads
		});

		UnitTestsRunner runner = mockSet.CreateUsingMocks<UnitTestsRunner>();

		mockSet.DbLiveProject.GetTestsAsync().Returns([.. Enumerable.Range(1, numberOfTests).Select(i => new TestItem
		{
			Name = $"t{i}.sql",
			FileData = GetFileData($"Tests/t{i}.sql")
		})]);

		mockSet.UnitTestItemRunner.RunTestAsync(Arg.Any<TestItem>())
			.Returns(new TestRunResult { IsSuccess = false, ErrorMessage = "failed" });

		UnitTestsFailedException ex = await Assert.ThrowsAsync<UnitTestsFailedException>(runner.RunAllTestsAsync);

		Assert.Equal(numberOfTests, ex.FailedCount);
		await mockSet.UnitTestItemRunner.Received(numberOfTests).RunTestAsync(Arg.Any<TestItem>());
		mockSet.Logger.DidNotReceive().Warning(Arg.Any<Exception?>(), FailedInParallel, Arg.Any<string>(), Arg.Any<string>());
	}

	[Fact]
	public async Task RunTest_Logs_Under_Its_Own_Context()
	{
		MockSet mockSet = new();

		UnitTestsRunner runner = mockSet.CreateUsingMocks<UnitTestsRunner>();

		await runner.RunAllTestsAsync();

		_ = mockSet.Logger.Received().ForContext(typeof(UnitTestsRunner));
		_ = mockSet.Logger.DidNotReceive().ForContext(typeof(UnitTestItemRunner));
	}

	private static FileData GetFileData(string relativePath)
	{
		return new FileData
		{
			Content = $"-- unit test mock content {Guid.NewGuid()}",
			RelativePath = relativePath
		};
	}
}