---
created: 2025-12-29
---
# Warnings of the server in the deployment log

## Idea
The log of a deployment shows the warnings that the server sent while a script ran, with the path of the file. From GitHub issue #57; the maintainer wrote there: not sure that we need it, may be useful in some cases.

Now they are lost: DbLive listens neither to `SqlConnection.InfoMessage` nor to `NpgsqlConnection.Notice` (a search in `src`, 2026-12-27).

What the server says and nobody sees:
- SQL Server: a procedure that calls a missing procedure is created with only a warning (`docs/llms/writing-tests.txt` §8.1). Such a procedure fails at its first call.
- SQL Server: the key of an index may be longer than the maximum, so an insert of a long value will fail.
- PostgreSQL: `raise notice` or `raise warning` of a data migration that reports its progress.

## Against it
Noise. On PostgreSQL every `drop ... if exists` of a missing object and every `create ... if not exists` of an existing one sends a notice (0096-107). On SQL Server `print` and the messages of `DBCC` come the same way as a warning. A log full of them hides the one that matters.

## Open questions
- [ ] Which messages at which level: PostgreSQL `WARNING` as a warning and `NOTICE` as debug? What tells a warning from `print` on SQL Server, where both have a low severity?
- [ ] The missing object on SQL Server: code files run in an order that may create the called procedure later, so the warning is often false. Show it only when the object is still missing after the code phase? Then it is a check of DbLive, not a message of the server.
- [ ] SQL tests: the messages of a failed test in its output?
