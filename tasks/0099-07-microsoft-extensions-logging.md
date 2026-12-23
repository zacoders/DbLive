---
type: feature
priority: medium
created: 2026-12-23
---
# Log to Microsoft.Extensions.Logging, and a minimum level for the console and the delegate

## Goal
An application that uses `Microsoft.Extensions.Logging` passes its `ILoggerFactory` to DbLive, and the log of DbLive goes where the application logs, under the log level filters of the application. `LogToConsole` and `LogTo(Action<string>)` take a minimum level.

Decision of the maintainer, 2026-12-23: a bridge from the Serilog logger inside DbLive to `ILoggerFactory`; the minimum level is part of the same task. Replacing Serilog inside DbLive is a separate idea: `tasks/ideas/microsoft-extensions-logging-instead-of-serilog.md`.

**Do it before the branch `more-test-frameworks` is merged.** `LogTo(Action<string>)` (0099-06-01) is not released yet, so its signature can still change. After the release the same change is a changed line in `PublicAPI.Shipped.txt`, a breaking change.

## Problem
1. **`Microsoft.Extensions.Logging` is not supported.** DbLive takes a Serilog logger or an `Action<string>`. The workarounds lose something:
   - `Serilog.Extensions.Logging` with `WriteTo.Providers(...)` over the `ILoggerProvider`s of the host: the filters of the host do not apply. Verified with DbLive 2.0.0: with `Logging:LogLevel:DbLive = Error`, `Information` and `Warning` still reach the provider.
   - `LogTo(line => logger.LogInformation(line))`: every event has the level Information, no category and no properties.
2. **The level is fixed.** `LogToConsole()` and `LogTo(Action<string>)` log Information and above. The error of a code file that fails in a round and is retried is logged at Debug (`src/DbLive/Deployers/Code/CodeDeployer.cs:245`), so only a user with a Serilog logger of their own can see it. A quieter log (Warning and above) is not possible either.

This matters when DbLive runs inside an application with a host. For a deployer that is a process of its own, as the docs recommend, `LogToConsole()` is enough.

## Public API
In `DbLive.DbLiveBuilderExtensions`. `LogLevel` and `ILoggerFactory` are those of `Microsoft.Extensions.Logging`:

```csharp
// new
public static DbLiveBuilder LogTo(this DbLiveBuilder builder, ILoggerFactory loggerFactory);
public static DbLiveBuilder LogToConsole(this DbLiveBuilder builder, LogLevel minimumLevel);

// changed, not released yet
public static DbLiveBuilder LogTo(this DbLiveBuilder builder, Action<string> writeLine, LogLevel minimumLevel = LogLevel.Information);
```

- `LogToConsole()` and `LogTo(Serilog.ILogger)` stay as they are. `LogToConsole(LogLevel)` is an overload, not an optional parameter: `LogToConsole()` is in 2.0.0, and changing it is a breaking change.
- `LogLevel` and not `LogEventLevel` of Serilog: no new Serilog type in the public API, so the idea above can be done later without changing these methods.
- `LogTo(ILoggerFactory)` has no level parameter: the filters of the application decide.
- No overload for `Microsoft.Extensions.Logging.ILogger`: it has one category for everything. The factory gives a category per class, and [the guidance for library authors](https://learn.microsoft.com/dotnet/core/extensions/logging-library-authors) recommends it for a stable public API.
- `LogToXUnitOutput` does not change. With another level: `LogTo(output.WriteLine, LogLevel.Debug)`.

## Plan
- [ ] `Microsoft.Extensions.Logging.Abstractions` in `Directory.Packages.props` and `DbLive.csproj`, version 8.0.0: the lowest that Npgsql 10 brings on .NET 8, so DbLive does not raise the minimum of an application. Both providers bring the package already, through SqlClient and Npgsql.
- [ ] An internal sink next to `WriteLineSink`, `ILogEventSink` over `ILoggerFactory`:
  - the category is `SourceContext`, or `DbLive` without it
  - the level maps by number: Verbose to Trace, ..., Fatal to Critical
  - the properties and `{OriginalFormat}` go to the state, the exception to `exception`
  - the text is `{Message:lj}`, without quotes around strings, as in `WriteLineSink`; it is rendered only when the logger is enabled
  - its Serilog logger has the minimum level Verbose, so that only the filters of the application apply
- [ ] `LogTo(ILoggerFactory)`. The builder does not dispose the factory.
- [ ] The minimum level in `LogToConsole` and `LogTo(Action<string>)`. `LogLevel.None` logs nothing.
- [ ] `MigrationsSaver` calls `ForContext` as the other classes do. It is the only one that does not, so its events have no category.
- [ ] The `cref`s to `LogTo(DbLiveBuilder, Action{string})` get the new parameter, otherwise the build fails: `WriteLineSink`, `DbLiveDeploymentTest`, `DbLiveBuilderExtensions` of `DbLive.xunit` and `DbLive.xunit.v3`
- [ ] `PublicAPI.Shipped.txt` of `DbLive`
- [ ] Unit tests in `DbLiveBuilderExtensionsTests`: category, level, properties and exception through a factory; a filter of the factory applies; the factory is not disposed with the builder; `null` throws; the minimum level of the delegate, with `None`

## Docs to update
- `docs/llms-full.txt` §2 ("Logging: Serilog"), §11.1 (the table of the extension methods)
- `docs/deployment/index.md` ("Logging"): `LogTo(ILoggerFactory)` with an example that takes the factory from the host, the minimum level, and `LogTo(Action<string>)`, which is missing there now
- The release note of `tasks/done/0099-06-01-testing-core.md`: it names `LogTo(Action<string> writeLine)`

## Done when
- [ ] The log of DbLive goes to an `ILoggerFactory` under its filters, with unit tests
- [ ] The minimum level works for the console and the delegate, with unit tests
- [ ] Docs updated, the release note of 0099-06-01 corrected

## Notes
- 2026-12-23: `LogTo(Serilog.ILogger)` was reviewed in 0096-80 and kept (decided 2026-11-14). This task does not change that decision.
- Verified on 2026-12-23 with a prototype on a copy of `src/DbLive`, outside the repository:
  - The API above builds for `net8.0`, `net9.0` and `net10.0` without warnings, with `PublicApiAnalyzers` on and `Microsoft.Extensions.Logging.Abstractions` 8.0.0.
  - `LogTo(Console.WriteLine)` and `LogTo(list.Add)` still compile: the new overload does not make them ambiguous.
  - The minimum level works for every value of `LogLevel`. `None` logs nothing: cast to `LogEventLevel` it is above `Fatal`.
  - Through `LoggerFactory` the category is the class name, properties and exceptions arrive, the filter `DbLive = Error` applies, and disposing the builder does not dispose the factory.
- DbLive logs four events at Debug: three in `CodeDeployer` (a file starts, succeeds, fails and will be retried), one in `FolderDeployer`. It logs nothing at Trace.
