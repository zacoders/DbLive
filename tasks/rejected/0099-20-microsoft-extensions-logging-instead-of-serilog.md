---
type: chore
priority: medium
created: 2026-12-23
rejected: 2026-12-25
---
# Microsoft.Extensions.Logging inside DbLive instead of Serilog

## Rejected
Maintainer, 2026-12-25 (chat): DbLive keeps Serilog. The maintainer likes its console output: one line per event, with the values in the message highlighted.

To keep that output without Serilog, DbLive would need a copy of its console of its own. That is a lot for one small dependency, with about 60 lines of tests to rewrite and the risk that an error of the log stops a deployment (see the Plan). An application with another logger has `LogTo(ILoggerFactory)` (0099-07).

What stays: a project that references Serilog 3.x itself does not restore with DbLive (`NU1605`) until it updates Serilog, and removing Serilog later is a breaking change. Propose it again when users meet this conflict.

## Goal
DbLive logs through `Microsoft.Extensions.Logging.Abstractions`. The packages `Serilog` and `Serilog.Sinks.Console` and the method `LogTo(Serilog.ILogger)` are gone.

It was planned for 3.0.0, which is a major version anyway, with `LogTo(Serilog.ILogger)` removed at once, without `[Obsolete]` in a release before.

## Problem
DbLive logs through Serilog inside, and every user gets `Serilog` and `Serilog.Sinks.Console` with the package.

- **Version conflicts.** A project that references an older Serilog itself does not restore with DbLive. Verified on 2026-12-23 with DbLive 2.0.0 and Serilog 3.1.1: `NU1605`, `Serilog.Sinks.Console` 6.1.1 needs Serilog 4.0.0 or later.
- **No choice of a logger for the user.** Other libraries of this kind depend on `Microsoft.Extensions.Logging` and not on Serilog (checked on nuget.org on 2026-12-23): `dbup-core` 6.1.1, `FluentMigrator.Runner.Core` 8.0.1, `grate.core` 2.3.0. So do Npgsql and Testcontainers.

`LogTo(ILoggerFactory)` (0099-07) is a bridge over Serilog and is not released yet. It comes out in the same release, so the users of `LogTo(Serilog.ILogger)` have a replacement.

## Public API
```csharp
// removed
public static DbLiveBuilder LogTo(this DbLiveBuilder builder, Serilog.ILogger logger);
```

`LogToConsole()`, `LogToConsole(LogLevel)`, `LogTo(Action<string>, LogLevel)`, `LogTo(ILoggerFactory)` and `LogToXUnitOutput` keep their signatures.

What a user does, for the release note:
- `LogTo(logger)` with a Serilog logger: `LogTo(new SerilogLoggerFactory(logger))` from the package `Serilog.Extensions.Logging`, or the `ILoggerFactory` of a host that logs to Serilog.
- A project that uses Serilog and got it only through DbLive references it itself.

## Plan
- [ ] The 16 classes that call `ForContext(typeof(X))` take a logger with the category of the class: `ILogger<X>`, or a logger from the factory. The categories stay the full names of the classes: the docs of `LogTo(ILoggerFactory)` promise them.
- [ ] The log calls of `src/DbLive` (about 54). No template has `{@...}` or `{$...}`.
- [ ] Without a `LogTo...` call nothing is logged, as now (`DbLiveBuilder.cs:36`, `Logger.None`).
- [ ] `LoggerFactorySink` goes away: `LogTo(ILoggerFactory)` registers the factory. The builder does not dispose it.
- [ ] A writer of DbLive's own for the console and the delegate, instead of `WriteLineSink` and the console sink: `[12:34:56 INF] message`, the exception on the next lines, one event at a time.
- [ ] `Serilog.Sinks.Console` out of `DbLive.csproj`, it and `Serilog` out of `src/Directory.Packages.props`, `global using Serilog` out of `Usings.cs`, `LogTo(Serilog.ILogger)` out of `PublicAPI.Shipped.txt`.
- [ ] Tests: `MockSet` has a substitute of `Serilog.ILogger`, and about 60 lines of `DbLive.Tests` check calls such as `Logger.Received().Information(...)`. `LogInformation` is an extension method, which NSubstitute cannot check, so the tests need a logger that collects the events. Also `ServiceCollectionExtensions` of `DbLive.PostgreSQL.Tests`, `DbLiveBuilderExtensionsTests` of `DbLive.Tests` and `DbLive.xunit.v3.Tests`, `DbLiveDeploymentTestTests`.
- [ ] Correct the release note of `done/0099-07-microsoft-extensions-logging.md`: "No change is needed to upgrade" is no longer true for a user of Serilog. Search the preview for `Serilog` and `LogTo`.

What must not change without notice:
- **An error of the log does not fail a deployment.** Serilog catches the exceptions of its sinks (0099-07, verified with a disposed factory). `Microsoft.Extensions.Logging` passes them on to the caller (not verified). A delegate can throw: the output of an xUnit test does it after the test has ended. So the writer catches the exceptions of the delegate, with a test.
- **The text of a message.** `LogTo(Action<string>)` and `LogTo(ILoggerFactory)` write an enum in quotes now (`Deploying folder "BeforeDeploy"`), the console without them (0099-07). Write it without quotes everywhere.

Open questions:
- [ ] The console: which colors? The console of Serilog colors its output. Proposed: only the level, for Warning and Error, and no color when the output is redirected.
- [ ] `LogTo(ILoggerFactory)`: does DbLive catch the exceptions of the application's loggers too, as now? Proposed: yes, in one small wrapper. Then a broken log never stops a deployment in the middle.

## Docs to update
- `docs/llms-full.txt` §2 ("Logging"), §11.1 (`LogToConsole`, the row of `LogTo(Serilog.ILogger)`)
- `docs/deployment/index.md` ("Logging"): the example with a Serilog logger, the sentence about its dispose; how to log to Serilog through `SerilogLoggerFactory`

## Done when
- [ ] No package of DbLive references Serilog, and `git grep Serilog -- src` finds nothing that uses it
- [ ] With the packed packages, a project that references Serilog 3.1.1 restores and builds
- [ ] With the packed packages, `LogTo(new SerilogLoggerFactory(logger))` logs to a Serilog logger: the steps of the release note work
- [ ] The console, the delegate and the factory have unit tests: level, category, exception, a delegate that throws
- [ ] Docs updated, the release note of 0099-07 corrected

## Notes
- Considered and not taken: Microsoft.Extensions.Logging inside, with `LogTo(Serilog.ILogger)` kept as a wrapper. The dependency on Serilog stays, and dropping it is the point.
- Considered and not taken: `Microsoft.Extensions.Logging.Console` for the console. It brings more packages and another format.
- History: `LogTo(Serilog.ILogger)` was kept on 2026-11-14 (0096-80), with the note that a move to `Microsoft.Extensions.Logging` would be a breaking change. On 2026-12-23 the maintainer chose the bridge of 0099-07 and kept this as an idea. On 2026-12-25 it was taken into work, from a review of the ideas before 3.0.0, and rejected the same day.
- 2026-12-25, the same messages through both kinds of factory (verified, `LogTo(ILoggerFactory)` of this branch): with `SerilogLoggerFactory` the output is the same as from Serilog directly, the color codes too. `AddConsole()` of Microsoft writes two lines per event, with the category and without the time; `SingleLine` and `TimestampFormat` change that, the category stays.
- 2026-12-25, DbUp for comparison (its source on GitHub, `dbup-core` 6.1.1): it depends on `Microsoft.Extensions.Logging.Abstractions` only. Its `LogToConsole()` is a class of its own that writes the whole line in the color of the level and does not highlight the values.
