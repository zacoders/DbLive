---
created: 2026-12-23
---
# Microsoft.Extensions.Logging inside DbLive instead of Serilog

## Idea
DbLive logs through Serilog inside, and every user gets `Serilog` and `Serilog.Sinks.Console` with the package. Log through `Microsoft.Extensions.Logging.Abstractions` instead and drop both packages.

`tasks/done/0099-07-microsoft-extensions-logging.md` adds `LogTo(ILoggerFactory)` as a bridge over Serilog. Its public methods stay the same here; only the bridge goes away.

Why:

- **Version conflicts.** A project that references an older Serilog itself does not restore with DbLive. Verified on 2026-12-23 with DbLive 2.0.0 and Serilog 3.1.1: `NU1605`, `Serilog.Sinks.Console` 6.1.1 needs Serilog 4.0.0 or later.
- **No choice of a logger for the user.** Other libraries of this kind depend on `Microsoft.Extensions.Logging` and not on Serilog (checked on nuget.org on 2026-12-23): `dbup-core` 6.1.1, `FluentMigrator.Runner.Core` 8.0.1, `grate.core` 2.3.0. So do Npgsql and Testcontainers.

It is a breaking change:

- `LogTo(Serilog.ILogger)` is removed; it is in the public API of 2.0.0. Instead: `LogTo(new SerilogLoggerFactory(logger))` from the package `Serilog.Extensions.Logging`, or the `ILoggerFactory` of a host that logs to Serilog.
- A project that uses Serilog and gets it only through DbLive must reference it itself.
- `LogToConsole`, `LogTo(Action<string>)`, `LogTo(ILoggerFactory)` and `LogToXUnitOutput` keep their signatures.

What it touches:

- 51 log calls, in 18 files that name `ILogger`; `ForContext(typeof(X))` becomes a logger with a category.
- `LogToConsole` and `WriteLineSink`: a formatter of DbLive's own for `[12:34:56 INF] message` with the exception on the next lines. The console of Serilog also colors its output.
- Tests: `MockSet`, `DbLive.Tests.Common` (`Serilog.Sinks.XUnit`), the `LogTo` tests.
- Docs: `docs/llms-full.txt` §2 and §11.1, `docs/deployment/index.md` ("Logging").

Considered and not proposed: Microsoft.Extensions.Logging inside, with `LogTo(Serilog.ILogger)` kept as a wrapper. The dependency on Serilog stays, and dropping it is the point.

History: `LogTo(Serilog.ILogger)` was kept on 2026-11-14 (0096-80), with the note that a move to `Microsoft.Extensions.Logging` would be a breaking change. What changes since: 0099-07 gives its users another way to pass their logger.

Came up 2026-12-23: the maintainer asked whether DbLive supports the standard .NET logging, chose the bridge for now, and asked to add this as an idea.

## Open questions
- [ ] When? Proposed: together with the next breaking change, not as a major release of its own. DbLive has no users besides the maintainer yet, so the change is cheap now and gets more expensive with every user.
- [ ] Mark `LogTo(Serilog.ILogger)` as `[Obsolete]` in a release before it, or remove it at once?
- [ ] The console: a small writer of DbLive's own, or `Microsoft.Extensions.Logging.Console`, which brings more packages and another format? Proposed: a writer of its own.
