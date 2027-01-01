using Microsoft.Extensions.DependencyInjection;
using Serilog;

namespace DbLive.PostgreSQL.Tests;

internal static class ServiceCollectionExtensions
{
	/// <summary>Logs to the output of the test, as <c>LogTo(output.WriteLine)</c> does for a <see cref="DbLiveBuilder"/>.</summary>
	public static void AddXUnitLogger(this IServiceCollection serviceCollection, ITestOutputHelper output)
	{
		_ = serviceCollection.AddSingleton<ILogger>(
			new LoggerConfiguration()
				.WriteTo.Sink(new WriteLineSink(output.WriteLine))
				.CreateLogger()
		);
	}
}
