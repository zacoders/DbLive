---
created: 2026-11-26
---
# Support for .NET 11

## Idea
.NET 11 was released on 2026-11-10: an STS release with 24 months of support, until November 2028, about when .NET 10 LTS ends. The DbLive packages target `net10.0` only, since 3.0.0 (`tasks/done/0099-17-drop-net8-and-net9.md`). An application on .NET 11 can use them already: NuGet takes the `net10.0` assets. Support means a `net11.0` target in the packages and the tests running on .NET 11, so that CI finds a difference of the runtime before a user does (as with the time spans of 0096-147, which the .NET 9 runtime read differently from .NET 8).

What it touches:

- `<TargetFramework>` of the packages, `<TargetFrameworks>` then: `DbLive`, `DbLive.MSSQL`, `DbLive.PostgreSQL`, `DbLive.xunit.v3`, `DbLive.Testcontainers.MSSQL`, `DbLive.Testcontainers.PostgreSQL`, `DbLive.Console`.
- The base image of the Docker image, `runtime:10.0-noble-chiseled-extra` in `src/DbLive.Console/Dockerfile`: one version of .NET, so it changes when `DbLive.Console` does.
- CI: `dotnet-version: 10.0.x` in `.github/workflows/cicd.yml` and `release-notes.yml`. Building `net11.0` needs the .NET 11 SDK; the maintainer's machine has SDK 11.0.101 (2026-12-25), and the solution builds with it without warnings.
- The test projects (`DbLive.Tests`, `DbLive.MSSQL.Tests`, `DbLive.PostgreSQL.Tests`, `DbLive.xunit.v3.Tests`, `DbLive.Tests.Common`) and the demos target one framework, `net10.0`.
- `src/Directory.Packages.props`: `Microsoft.Extensions.*`, `System.IO.Hashing` are on 10.0.x.
- Docs: `docs/llms/project.txt` Section 2 ("Target framework"), Section 3.3 (the file-based app of .NET 10 sets `PublishAot=true` by default, verified with the .NET 10.0.404 SDK; check the .NET 11 SDK).

The template (`DbLive.Templates`, `MyDb`, `MyDb.Tests`) stays on `net10.0`, so `docs/llms/project.txt` Section 18.1 and `docs/gettingstarted.md` "With the template" do not change.

## First step: tests on .NET 11 in CI
Proposed on 2026-12-25, not decided. No `net11.0` target: CI runs the `net10.0` build of the tests on the .NET 11 runtime too. A difference between runtimes is found without a second build of the packages, and an application on .NET 11 takes the `net10.0` build anyway.

- Why: `System.Text.Json` of .NET 9 and later made a SQL test pass by mistake (0099-17-01). The tests ran on one runtime, .NET 8 then, so CI did not see it. Now they run on .NET 10 only; 0096-147 was a difference of the same kind.
- What: `DbLive.Tests` and `DbLive.PostgreSQL.Tests`, about 30 seconds on the maintainer's machine. `DbLive.MSSQL.Tests` takes about 90 seconds.
- How: `DOTNET_ROLL_FORWARD=LatestMajor` for `dotnet test`, with the .NET 11 runtime installed. The two runs of `DbLive.PostgreSQL.Tests` go one after the other: its container has a fixed name, so two at once fail with `Conflict. The container name "/DbLive.PostgreSQL.Tests" is already in use` (verified).
- Verified on 2026-12-25, in a copy with the test projects on `net10.0`, on .NET 11.0.1 with the fix of 0099-17-01: `DbLive.Tests` (932), `DbLive.PostgreSQL.Tests` (148), `DbLive.MSSQL.Tests` (244) and `DbLive.xunit.v3.Tests` (25) pass.
- [ ] Take it as a task of 3.0.0?
- [ ] Install only the .NET 11 runtime in CI, or the SDK too? With the SDK and without a `global.json`, `dotnet` takes the newest one, so the packages would be built with SDK 11.

## Open questions

- [x] Drop `net8.0` and `net9.0`? The support of both ended on 2026-11-10. A user on .NET 8 or 9 would stay on the last DbLive version that targets it; for such a user the upgrade is breaking. Maintainer, 2026-11-26: keep both for now. Maintainer, 2026-12-25: drop both in 3.0.0, done in `tasks/done/0099-17-drop-net8-and-net9.md`.
- [ ] Run the tests on every target framework (multi-targeted test projects), or on the lowest and the highest only? The database tests take most of the CI time.
- [x] The template: stay on `net10.0` (LTS) or move to `net11.0`? Maintainer, 2026-11-26: the template stays on `net10.0`.
- [ ] Now, or when a user asks? DbLive has no users besides the maintainer yet.

Came up 2026-11-26: the maintainer asked to add the idea.
