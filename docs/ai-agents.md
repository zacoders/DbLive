# For AI Agents

Coding assistants (Claude Code, Copilot, Cursor and others) increasingly write the migrations, procedures and tests in a project. DbLive publishes a reference written for them: one page to read always, and files with the details, of which an assistant opens the ones that its task needs.

| File | Purpose |
|------|---------|
| [llms.txt](https://zacoders.github.io/DbLive/llms.txt) | What DbLive is, the hard rules (for example: never edit an applied migration, code files must be re-runnable, no `GO` in SQL Server test files), the file names, the known limitations, and the list of the files below in the [llms.txt](https://llmstxt.org) format, each with the tasks it is for. |
| `llms/<topic>.txt`, for example [llms/migrations.txt](https://zacoders.github.io/DbLive/llms/migrations.txt) | The details of one topic: migrations, code objects, writing SQL tests, settings, transactions, the C# API, exceptions with their fixes and others, with the recipes for common tasks. |

The reference is written from the source code and states exact behaviour, including limitations and pitfalls that the narrative pages only mention briefly. No file is longer than 30,000 characters: some tools that assistants read files and web pages with cut a longer one, or give the assistant a summary of it.

## Using it in your project

Point your assistant at the reference from the instructions file it reads automatically (`AGENTS.md`, `CLAUDE.md`, `.github/copilot-instructions.md`, `.cursor/rules`):

```markdown
## Database (DbLive)

The database is managed with DbLive (https://github.com/zacoders/DbLive).
SQL lives in `src/MyDb/Scripts` (Migrations, Code, Tests).
Before changing anything there, read https://zacoders.github.io/DbLive/llms.txt,
follow its hard rules, and open the files it lists for your task. Deploy locally with the `MyDb.Deploy` console app;
run SQL tests with `dotnet test src/MyDb.Tests`, one of them with
`--filter "DisplayName~<part of its path>"`. Every procedure, function and view has a test that calls it.
```

For offline use, or to pin the documentation to the DbLive version you use, copy [`docs/llms.txt` and the folder `docs/llms/`](https://github.com/zacoders/DbLive/tree/main/docs) of the tag of that version into the repository (for example `docs/dblive/`), and reference that path instead. Tell the assistant to open the files from the copy: the links in `llms.txt` lead to the newest version.

Up to DbLive 2.0 the reference was one file, `llms-full.txt`. If the instructions file of your project names it, change the address to `llms.txt`.
