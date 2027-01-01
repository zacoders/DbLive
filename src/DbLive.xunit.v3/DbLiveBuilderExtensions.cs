using Xunit;

namespace DbLive.xunit;

/// <summary>
/// Configures a <see cref="DbLiveBuilder"/> in an xUnit test.
/// </summary>
public static class DbLiveBuilderExtensions
{
	/// <summary>
	/// Logs to the output of the xUnit test, which shows the log of DbLive next to the result of the test.
	/// Calls <see cref="global::DbLive.DbLiveBuilderExtensions.LogTo(DbLiveBuilder, Action{string}, Microsoft.Extensions.Logging.LogLevel)"/>
	/// with <c>output.WriteLine</c>.
	/// </summary>
	/// <param name="builder">The builder instance to configure.</param>
	/// <param name="output">The output of the test, from its constructor or <c>TestContext.Current.TestOutputHelper</c>.</param>
	/// <returns>The same builder instance for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="output"/> is null.</exception>
	public static DbLiveBuilder LogToXUnitOutput(this DbLiveBuilder builder, ITestOutputHelper output)
	{
		ArgumentNullException.ThrowIfNull(output);

		return builder.LogTo(output.WriteLine);
	}
}
