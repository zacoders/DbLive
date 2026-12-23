using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting.Display;

namespace DbLive.Common;

/// <summary>
/// The sink of <see cref="DbLiveBuilderExtensions.LogTo(DbLiveBuilder, Action{string}, Microsoft.Extensions.Logging.LogLevel)"/>: one call of the delegate per event.
/// </summary>
internal sealed class WriteLineSink(Action<string> writeLine) : ILogEventSink
{
	/// <summary>
	/// The default template of <c>Serilog.Sinks.XUnit</c>, which <c>LogToXUnitOutput</c> of <c>DbLive.xunit</c> used before it called
	/// this sink: the lines in the output of a test stay the same.
	/// </summary>
	internal const string OutputTemplate = "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}";

	private readonly MessageTemplateTextFormatter _formatter = new(OutputTemplate);
	private readonly object _sync = new();

	public void Emit(LogEvent logEvent)
	{
		using StringWriter text = new();
		_formatter.Format(logEvent, text);

		// the tests of RunAllTestsAsync log in parallel, and a delegate of the user (a list, a StringBuilder) need not be thread-safe.
		lock (_sync)
		{
			// as Serilog.Sinks.XUnit does: without the new line of the template, which WriteLine adds.
			writeLine(text.ToString().Trim());
		}
	}
}
