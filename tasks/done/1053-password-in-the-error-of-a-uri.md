---
type: bug
priority: high
created: 2027-01-01
closed: 2027-01-01
---
# Command-line tool: a part of the password is in the error of a URI

## Release note
None. The command-line tool is new in this release.

## Problem
Found while working on 1052, by the code review of 2027-01-01.

The password in the URI has an `@` and then a `/` or a `?`, and they are not percent-encoded. The first `@` ends the user, so the rest of the password becomes the host, the database or a parameter, and the error shows it. Verified in the image:

```text
DBLIVE_CONNECTION=postgresql://user:p@ss?secret@host:5432/db

The parameter 'secret@host:5432/db' of the URI in DBLIVE_CONNECTION is not supported. ...
```

With a `/` the tool takes the URI, and then connects to the host `ss` and the database `secret@host:5432/db`. The output goes to the log of a pipeline, and `docs/docker.md` says that the tool never writes the connection string there.

## Where
`src/DbLive.Console/PostgreSqlUri.cs`, `ToConnectionString`: the check for an `@` left over ran only when the URI has no user.

## Fix
An `@` that does not end the user makes the URI invalid. The error for that does not show the URI.

## Docs to update
- `docs/docker.md`, "The connection string"
- `docs/llms/docker-image.md` §19.2

## Done when
- [x] A URI with an `@` after the one that ends the user is an error without any part of the URI, with unit tests for the parameter, the database and the host
- [x] Docs updated

## Notes
- An `@` in the value of a parameter, `?application_name=me@host`, worked and is an error now: write `%40`. The tool cannot tell it from a part of a password. The message and the docs say so.
- Not found: a password with one `@` and no other `@` in the URI, because the host is missing, `postgresql://user:p@ss/db`. It is a valid URI with the host `ss`.

## Result
- One condition in `ToConnectionString`, and the message names the `@` in the rest of the URI.
- Tests: 5 more cases of `Invalid_uri_is_an_error_without_the_password`. 4 failed before the fix; the one with the password in the port was an error already.
