namespace DbLive.xunit.v3.Tests;

public class DbLiveBuilderExtensionsTests
{
	[Fact]
	public void LogToXUnitOutput_WritesTheLogToTheOutputOfTheTest()
	{
		ITestOutputHelper output = Substitute.For<ITestOutputHelper>();
		using DbLiveBuilder builder = new DbLiveBuilder().LogToXUnitOutput(output);

		builder.GetRequiredService<Serilog.ILogger>().Information("Deployed {Count} migrations", 2);

		output.Received(1).WriteLine(Arg.Is<string>(line => line.EndsWith("INF] Deployed 2 migrations")));
	}

	[Fact]
	public void LogToXUnitOutput_NullOutput_Throws()
	{
		using DbLiveBuilder builder = new();

		_ = Assert.Throws<ArgumentNullException>(() => builder.LogToXUnitOutput(null!));
	}
}
