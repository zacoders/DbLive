using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting.Display;
using ILoggerFactory = Microsoft.Extensions.Logging.ILoggerFactory;
using LogLevel = Microsoft.Extensions.Logging.LogLevel;

namespace DbLive.Common;

/// <summary>
/// The sink of <see cref="DbLiveBuilderExtensions.LogTo(DbLiveBuilder, ILoggerFactory)"/>: passes each event to the logger of its category.
/// </summary>
internal sealed class LoggerFactorySink(ILoggerFactory loggerFactory) : ILogEventSink
{
	/// <summary>
	/// The category of an event without a class. The categories of the classes start with it too (<c>DbLive.Deployers...</c>),
	/// so a filter for <c>DbLive</c> applies to the whole log.
	/// </summary>
	internal const string DefaultCategory = "DbLive";

	// as WriteLineSink: without quotes around strings.
	private static readonly MessageTemplateTextFormatter MessageFormatter = new("{Message:lj}");

	public void Emit(LogEvent logEvent)
	{
		Microsoft.Extensions.Logging.ILogger logger = loggerFactory.CreateLogger(GetCategory(logEvent));

		// the levels have the same numbers in both libraries: Verbose and Trace are 0, Fatal and Critical are 5.
		LogLevel level = (LogLevel)logEvent.Level;

		if (logger.IsEnabled(level))
		{
			logger.Log(level, eventId: default, new State(logEvent), logEvent.Exception, static (state, _) => state.ToString());
		}
	}

	private static string GetCategory(LogEvent logEvent)
		=> logEvent.Properties.TryGetValue(Constants.SourceContextPropertyName, out LogEventPropertyValue? value)
			&& value is ScalarValue { Value: string sourceContext }
				? sourceContext
				: DefaultCategory;

	/// <summary>
	/// The event in the form that the providers of Microsoft.Extensions.Logging read: the properties by name, the template as
	/// <c>{OriginalFormat}</c>, and the text from <see cref="ToString"/>, which the JSON console calls instead of the formatter.
	/// </summary>
	private sealed class State(LogEvent logEvent) : ReadOnlyCollection<KeyValuePair<string, object?>>(GetValues(logEvent))
	{
		public override string ToString()
		{
			using StringWriter text = new();
			MessageFormatter.Format(logEvent, text);
			return text.ToString();
		}

		private static List<KeyValuePair<string, object?>> GetValues(LogEvent logEvent)
		{
			List<KeyValuePair<string, object?>> values = [];

			foreach ((string name, LogEventPropertyValue value) in logEvent.Properties)
			{
				// it is the category.
				if (name != Constants.SourceContextPropertyName)
				{
					values.Add(new(name, value is ScalarValue scalar ? scalar.Value : value));
				}
			}

			values.Add(new("{OriginalFormat}", logEvent.MessageTemplate.Text));
			return values;
		}
	}
}
