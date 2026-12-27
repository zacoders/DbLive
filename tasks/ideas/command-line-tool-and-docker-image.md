---
created: 2024-01-20
---
# A command-line tool and a Docker image that deploy a folder of scripts

## Idea
Deploy a DbLive project without writing C#: a command-line tool that takes a folder of scripts and a connection string, and a Docker image with the tool in it, like the one of Flyway. From GitHub issues #35 (console app) and #36 (Docker image).

Who needs it: a team without .NET. Today every project needs a deployer in C#, so an application in PHP or Python with a PostgreSQL database needs the .NET SDK in its pipeline.

## What is there
- `SetScriptsFolder` deploys a folder of scripts that are not built into an assembly. It was made mainly for this tool (`tasks/done/0096-31-embed-scripts-in-assembly.md`).
- `src/DbLive.Console` is an empty stub (`Hello, World!`), not published. `docs/llms.txt` ("What a DbLive project has", "Known limitations") and `docs/deployment/index.md` say that DbLive has no command-line tool.

## What it touches
- **The tests.** `[SqlFact]` and `[SqlDeployFact]` are C#. Without a command that runs the SQL tests, such a team gets the deployment and not the check of it, and the check is what DbLive is for (0099-05).
- **Safety.** Rule 12: the SQL tests never run on a production database. A `test` command next to `deploy`, with the same connection string argument, makes that mistake easy.
- **The arguments are a public interface**, with the same promise as the API of the packages (`docs/versioning.md`).
- **Native AOT** is not supported (§2), so a single file without .NET must be self-contained and is large.

## Open questions
- [ ] The first step: a `dotnet tool`, which still needs the SDK, or the image at once, which does not?
- [ ] One tool with both providers and a `--provider` argument, or one for each?
- [ ] Commands: `deploy`, `deploy --breaking`, `test`? Does `test` start its own container, and how from inside a container?
- [ ] Remove the stub `src/DbLive.Console` until then?
- [ ] Now, or when a user asks?
