---
type: bug
priority: high
created: 2027-01-01
closed: 2027-01-01
---
# Command-line tool: `sslrootcert` in the URI does not check the certificate of the server

## Release note
None. The command-line tool is new in this release.

## Problem
Found by the checks of 2027-01-01 before the release of 3.0.0.

The tool takes a URI, the form that users know from `psql`, and turns it into a connection string of Npgsql. `sslrootcert` names the certificates to check the server against, and libpq does check it. The tool connects without a check and says nothing, so the password and the scripts can go to another server, without TLS too. Verified with `psql` of PostgreSQL 19 and Npgsql 10.0.1, on a server without TLS and on one whose certificate is of an authority of its own:

| URI | `psql` | The tool before the fix |
| --- | --- | --- |
| `?sslrootcert=system`, server without TLS | `server does not support SSL, but SSL was required` | connects without TLS |
| `?sslrootcert=system`, unknown authority | `certificate verify failed` | connects |
| `?sslmode=require&sslrootcert=system` | `weak sslmode "require" may not be used with sslrootcert=system (use "verify-full")` | connects |
| `?sslmode=require&sslrootcert=<file of another authority>` | `certificate verify failed` | connects |

## Where
`src/DbLive.Console/PostgreSqlUri.cs`: `system` became a connection string without `Root Certificate`, and nothing set the mode. Npgsql checks the certificate with `VerifyCA` and `VerifyFull` only; with `Require` and `Prefer` it ignores `Root Certificate`.

## Fix
As in libpq ([`sslrootcert`](https://www.postgresql.org/docs/current/libpq-connect.html#LIBPQ-CONNECT-SSLROOTCERT), [`sslmode`](https://www.postgresql.org/docs/current/libpq-ssl.html)):

- `sslrootcert=system` without `sslmode` is `verify-full`; with a weaker `sslmode` it is an error, exit code 2.
- `sslmode=require` with a file is `verify-ca`.

Before the release, because after it the change would need `breaking: true`.

## Docs to update
- `docs/docker.md`, "The connection string"
- `docs/llms/docker-image.md` §19.2

## Done when
- [x] `sslrootcert=system` without `sslmode` is `SSL Mode=VerifyFull`, with a unit test
- [x] `sslrootcert=system` with a weaker `sslmode` is an error that says what to write, with a unit test
- [x] `sslmode=require` with a file is `SSL Mode=VerifyCA`, with a unit test, in both orders of the parameters
- [x] Docs updated

## Notes
- A file without `sslmode` stays as it is: no check. `psql` does not protect the connection there either: its check fails, and it connects again without TLS (verified).
- The connection string of Npgsql is not changed: there the user writes the mode of Npgsql. The docs say that `Require` ignores `Root Certificate`.
- The base image has the certificates of the known authorities in `/etc/ssl/certs` (verified).

## Result
- `PostgreSqlUri.SetSslModeOfRootCertificate` sets the mode after all parameters are read, so their order does not matter.
- Tests: 3 more cases of `Uri_is_converted_to_the_connection_string_of_Npgsql`, and `System_certificates_with_a_weaker_sslmode_are_an_error`, 6 cases. All 9 failed before the fix. All tests of `DbLive.Console.Tests` pass.
