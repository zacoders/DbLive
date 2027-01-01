---
type: feature
priority: medium
created: 2026-12-23
closed: 2026-12-23
---
# Log to Microsoft.Extensions.Logging, and a minimum level for the console and the delegate

## Release note
DbLive logs to `Microsoft.Extensions.Logging`, and the console takes a minimum level.

- `LogTo(ILoggerFactory)` on `DbLiveBuilder`: the log of DbLive goes where the application logs, under its log level filters: `builder.LogTo(host.Services.GetRequiredService<ILoggerFactory>())`. The category is the full name of the class that logs, so `"DbLive": "Warning"` in `Logging:LogLevel` applies to the whole log.
- `LogToConsole(LogLevel minimumLevel)`: `Warning` for a quiet log, `Debug` for the error of every failed attempt of a code file that is retried. `LogToConsole()` logs Information and above, as before.

`DbLive` now references `Microsoft.Extensions.Logging.Abstractions` 10.0.0 or later. The providers brought the package already, `DbLive.MSSQL` in version 9. If a project of yours references a lower version itself, raise it: the restore fails with `NU1605` otherwise.

## Goal
An application that uses `Microsoft.Extensions.Logging` passes its `ILoggerFactory` to DbLive, and the log of DbLive goes where the application logs, under the log level filters of the application. `LogToConsole` and `LogTo(Action<string>)` take a minimum level.

Decision of the maintainer, 2026-12-23: a bridge from the Serilog logger inside DbLive to `ILoggerFactory`; the minimum level is part of the same task. Replacing Serilog inside DbLive was a separate task, rejected on 2026-12-25: `tasks/rejected/0099-20-microsoft-extensions-logging-instead-of-serilog.md`.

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
- [x] `Microsoft.Extensions.Logging.Abstractions` in `Directory.Packages.props` and `DbLive.csproj`, version 8.0.0: the lowest that Npgsql 10 brings on .NET 8, so DbLive does not raise the minimum of an application. Both providers bring the package already, through SqlClient and Npgsql.
- [x] An internal sink next to `WriteLineSink`, `ILogEventSink` over `ILoggerFactory`:
  - the category is `SourceContext`, or `DbLive` without it
  - the level maps by number: Verbose to Trace, ..., Fatal to Critical
  - the properties and `{OriginalFormat}` go to the state, the exception to `exception`
  - the text is `{Message:lj}`, without quotes around strings, as in `WriteLineSink`; it is rendered only when the logger is enabled
  - its Serilog logger has the minimum level Verbose, so that only the filters of the application apply
- [x] `LogTo(ILoggerFactory)`. The builder does not dispose the factory.
- [x] The minimum level in `LogToConsole` and `LogTo(Action<string>)`. `LogLevel.None` logs nothing.
- [x] `MigrationsSaver` calls `ForContext` as the other classes do. It is the only one that does not, so its events have no category.
- [x] The `cref`s to `LogTo(DbLiveBuilder, Action{string})` get the new parameter, otherwise the build fails: `WriteLineSink`, `DbLiveDeploymentTest`, `DbLiveBuilderExtensions` of `DbLive.xunit` and `DbLive.xunit.v3`
- [x] `PublicAPI.Shipped.txt` of `DbLive`
- [x] Unit tests in `DbLiveBuilderExtensionsTests`: category, level, properties and exception through a factory; a filter of the factory applies; the factory is not disposed with the builder; `null` throws; the minimum level of the delegate, with `None`

## Docs to update
- `docs/llms-full.txt` §2 ("Logging: Serilog"), §11.1 (the table of the extension methods)
- `docs/deployment/index.md` ("Logging"): `LogTo(ILoggerFactory)` with an example that takes the factory from the host, the minimum level, and `LogTo(Action<string>)`, which is missing there now
- The release note of `tasks/done/0099-06-01-testing-core.md`: it names `LogTo(Action<string> writeLine)`

## Done when
- [x] The log of DbLive goes to an `ILoggerFactory` under its filters, with unit tests
- [x] The minimum level works for the console and the delegate, with unit tests
- [x] Docs updated, the release note of 0099-06-01 corrected

## Notes
- 2026-12-23: `LogTo(Serilog.ILogger)` was reviewed in 0096-80 and kept (decided 2026-11-14). This task does not change that decision.
- Verified on 2026-12-23 with a prototype on a copy of `src/DbLive`, outside the repository:
  - The API above builds for `net8.0`, `net9.0` and `net10.0` without warnings, with `PublicApiAnalyzers` on and `Microsoft.Extensions.Logging.Abstractions` 8.0.0.
  - `LogTo(Console.WriteLine)` and `LogTo(list.Add)` still compile: the new overload does not make them ambiguous.
  - The minimum level works for every value of `LogLevel`. `None` logs nothing: cast to `LogEventLevel` it is above `Fatal`.
  - Through `LoggerFactory` the category is the class name, properties and exceptions arrive, the filter `DbLive = Error` applies, and disposing the builder does not dispose the factory.
- DbLive logs four events at Debug: three in `CodeDeployer` (a file starts, succeeds, fails and will be retried), one in `FolderDeployer`. It logs nothing at Trace.
- The state leaves out `SourceContext`: it is the category. `{OriginalFormat}` is the last property, where the loggers of Microsoft.Extensions.Logging put it.
- The state has the text in `ToString()` too: the JSON console writes `State.Message` with it, not with the formatter. A list as the state would print its type name there.
- The text puts an enum in quotes (`Deploying folder "BeforeDeploy"`), as `WriteLineSink` does: `MessageTemplateTextFormatter` with `{Message:lj}`. The console sink of Serilog writes it without quotes.
- An exception in the sink does not fail a deployment: Serilog catches the exceptions of its sinks. Verified with a factory that was already disposed: the deployment completed, with nothing in the log.
- Verified on 2026-12-23 with packed packages from a local feed:
  - A project with only `DbLive.PostgreSQL` gets `Microsoft.Extensions.Logging.Abstractions` 8.0.0 on `net8.0` and 10.0.0 on `net10.0`, the versions of Npgsql.
  - A `net8.0` application with a host (`Microsoft.Extensions.Hosting` 8.0.1, the JSON console) deployed to PostgreSQL in Docker with `Logging:LogLevel:DbLive` set to `Debug`, `Warning` and `None`: the level applies, every event has the category of its class, the error of a retried code file is there at Debug, and the factory works after the builder is disposed.
- Found: restore fails on an advisory of 2026-12-10 for `Microsoft.Bcl.Cryptography`, also without this change: `tasks/done/0099-07-01-vulnerable-bcl-cryptography.md`. The builds and tests of this task ran with `-p:NuGetAudit=false`.

- Two integration tests with tight time limits failed in some runs and passed in others: `MsSqlDADropDbTests.Drops_a_database_in_use_without_waiting_for_rollback_immediate` (2.2 s with a limit of 2 s, while all test projects ran at once) and `TransactionTimeoutTests.Setup_and_test_that_each_fit_into_UnitTestItemTimeout_pass_together` on PostgreSQL (`pg_sleep(2)` with a limit of 3 s). Not from this change: in a plain `postgres:18` container without DbLive, one `pg_sleep(2)` of 22 took 4.5 s on the same machine.

## Result
- `LoggerFactorySink` (`src/DbLive/Common/LoggerFactorySink.cs`, internal) behind `LogTo(ILoggerFactory)`; `LogToConsole(LogLevel)`; `minimumLevel` in `LogTo(Action<string>)`. In `PublicAPI.Shipped.txt` of `DbLive` two lines are added, and the line of `LogTo(Action<string>)`, not released yet, is changed.
- `Microsoft.Extensions.Logging.Abstractions` 8.0.0 in `DbLive`; `Microsoft.Extensions.Logging` 10.0.2 in `DbLive.Tests` only, for a real `LoggerFactory` with filters.
- `MigrationsSaver` logs under its own category.
- Tests: in `DbLiveBuilderExtensionsTests` the minimum level of the console and the delegate for every `LogLevel`, and through a factory the category, level, properties, text and exception, the filters, the dispose and `null`; the category of `MigrationsSaver` in `MigrationsSaverTests`. All test projects of the solution pass, and `package-tests.cs` with the packed packages.
- Docs: `docs/llms-full.txt` §2 and §11.1, `docs/deployment/index.md` ("Logging"). The release note of 0099-06-01 has the new signature of `LogTo(Action<string>)`.
