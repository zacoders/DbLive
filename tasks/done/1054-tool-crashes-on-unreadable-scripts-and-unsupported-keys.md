---
type: bug
priority: medium
created: 2027-01-01
closed: 2027-01-01
---
# Command-line tool: a stack trace and exit code 139 for scripts it may not read and for some keys of SqlClient

## Release note
None. The command-line tool is new in this release.

## Problem
Found while working on 1052, by the code review of 2027-01-01.

The tool promises exit code 2 when it was called in a wrong way, with a message that says what to correct. In two cases it ends with an unhandled exception instead: a stack trace and, in the container, exit code 139. Verified in the image:

- **The user of the container may not read the scripts.** It has no root permissions, so a folder with the mode 0700 on Linux is enough: `UnauthorizedAccessException: Access to the path '/scripts' is denied.`
- **The connection string of SQL Server has a key that `SqlClient` knows and does not support**: `Network Library`, `Connection Reset`, `Context Connection`.

A single file that the tool may not read gives exit code 1, with a stack trace too.

The exit codes are a public interface from 3.0.0 on (`docs/versioning.md`).

## Where
- `src/DbLive.Console/CommandLineTool.cs`, `GetProject`
- `src/DbLive.Console/MsSqlProvider.cs`, `ReadConnectionString`: caught `ArgumentException` and `FormatException` only
- `src/DbLive.Console/ErrorText.cs`

## Fix
- A folder that cannot be read is a `UsageException` with the two ways out: `chmod -R o+rX`, or `docker run --user`.
- Every exception of `SqlConnectionStringBuilder` means that the connection string is not valid.
- A file that cannot be read: exit code 1 as before, with the message of the exception only, which has the path.

## Docs to update
- `docs/docker.md`: the user of the container, the exit codes
- `docs/llms/docker-image.md` §19.1, §19.4

## Done when
- [x] A scripts folder that the user of the container may not read exits with 2, with a check in `image-tests.cs`
- [x] A key that `SqlClient` does not support exits with 2 and does not show the connection string, with a unit test
- [x] A script that cannot be read exits with 1 without a stack trace, with a unit test
- [x] Docs updated

## Notes
- Verified by trying six values for every key: `SqlConnectionStringBuilder` (6.1.8) throws `NotSupportedException`, `InvalidOperationException`, and `OverflowException` for a large number (`Connect Timeout=99999999999`), next to the two that were caught. `NpgsqlConnectionStringBuilder` (10.0.1) throws only `ArgumentException`, so `PostgreSqlProvider` stays as it is.
- The check reads all folders, not only up to the first file. Otherwise the exit code would depend on which folder comes first.
- The check of the folder is in `image-tests.cs`, not in a unit test: Windows has no such permissions. It mounts a `tmpfs` of root with the mode 0700, which works on Windows too.
- Both ways out of the message work in the image (verified).

## Result
- `CommandLineTool.HasScripts`, new; `MsSqlProvider.ReadConnectionString` catches every exception; `ErrorText` has a case for `UnauthorizedAccessException` and `IOException`.
- Tests: 4 more cases of `Invalid_connection_string_exits_with_2_and_does_not_show_the_password`, `Script_that_cannot_be_read_exits_with_1_without_a_stack_trace` for both commands, and a check in `image-tests.cs`. All tests of `DbLive.Console.Tests` and all checks of the image pass.
