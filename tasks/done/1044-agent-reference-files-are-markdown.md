---
type: docs
priority: medium
created: 2026-12-31
closed: 2026-12-31
---
# The files of `docs/llms/` are `.md`, in the repository and on the site

## Release note
None. Docs only: the files of `llms/` were not published before this release.

## Problem
The files of `docs/llms/` are Markdown with the extension `.txt`. The preview of VS Code does not open them, so they are hard to read in a review: for one the maintainer made a copy with `.md`.

An agent does not need `.txt`. It needs the Markdown itself instead of an HTML page.

The addresses can change now: the folder is not in `main` yet, and `https://zacoders.github.io/DbLive/llms/code.txt` answers 404 (verified 2026-12-31). After the release of 3.0 users have links to them.

## Fix
- `docs/llms/*.txt` become `*.md`, and their addresses too.
- MkDocs makes an HTML page of every `.md` file, and `mkdocs build --strict` fails because the files are not in `nav` (verified). So `mkdocs.yml` excludes the folder, and `docs.yml` copies it to the site after the build.
- `docs/llms.txt` keeps its name: it is the one of the [llms.txt](https://llmstxt.org) format. `.vscode/settings.json` opens it as Markdown.
- `<file>` and `<path>` outside of code are HTML tags in Markdown, and a preview does not show them. They go into code.

## Docs to update
- `docs/llms.txt`, `docs/llms/*.md`, `docs/ai-agents.md`, `docs/versioning.md`, `docs/unit-testing/deployment-tests.md`: the names and the links
- `Development.md` ("Documentation"), `tasks/README.md` (the template)

## Done when
- [x] No file but closed and rejected tasks names `docs/llms/*.txt`
- [x] `llms-docs.cs` reads the `.md` files and passes, and still fails on a wrong file
- [x] `mkdocs build --strict` passes, and the site has the files as they are, without HTML pages of them
- [x] A Markdown preview shows the whole text of every file

## Notes
- 2026-12-31, maintainer: `.md` everywhere. Not `.md` in the repository and `.txt` on the site: `docs/ai-agents.md` tells users to copy the folder into their repository, and the names in the copy would differ from the ones in `llms.txt`.
- GitHub Pages serves `.md` as `text/markdown; charset=utf-8` (verified 2026-12-31 on the site of another project).
- Verified 2026-12-31 on a copy of the docs: `mkdocs build --strict` passes and makes no page of `docs/llms/`; after the copy the 14 files on the site are the same as in the repository, and every link of `llms.txt` to them has its file.
- Verified with files broken on purpose: `llms-docs.cs` fails on a reference to a section that does not exist, and when `code.md` is `code.txt` again.
- The preview: `markdown-it`, the parser of VS Code, found 19 HTML tags outside of code in the old files, and none now.
- Not checked: that WebFetch gets a `.md` file whole. It can be seen only on the published site, and "After a release" of `Development.md` has the check.

## Result
- `docs/llms/*.txt` are `*.md`, with the same sections and numbers. The addresses are `https://zacoders.github.io/DbLive/llms/<file>.md`. `docs/llms.txt` keeps its name.
- `mkdocs.yml` excludes the folder, and `docs.yml` copies it to the site after the build. A local `mkdocs serve` does not have it.
- `llms-docs.cs` reads `.md` and writes the address in "Sections by file" as code. Two error messages, in `project.md` and `running-tests.md`, are code too.
- The names are changed in the docs, the comments in `src/`, the open tasks and ideas, and the release note of 1005. The other closed tasks and the rejected ones keep the old names: they are history.
- `.vscode/settings.json` opens `docs/llms.txt` as Markdown.
