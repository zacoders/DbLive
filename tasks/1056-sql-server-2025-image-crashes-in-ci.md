---
type: chore
priority: medium
created: 2027-01-01
---
# SQL Server 2025 crashes at its start in CI: remove the workaround when CU12 is out

## Problem
Found while working on 1052.

`sqlservr` in the image `mcr.microsoft.com/mssql/server:2025-latest` sometimes crashes at its start, before it accepts a connection. All tests of the project that started the container fail with `ContainerNotRunningException`. It failed the first attempt of both runs of CICD for the pull request #101.

It is a defect of the image, reported in [mssql-docker 974](https://github.com/microsoft/mssql-docker/issues/974) and [977](https://github.com/microsoft/mssql-docker/issues/977) with the stacks that we got. The last comment of 974 says that the fix comes in CU12 of SQL Server 2025. On 2027-01-01 the newest image is CU11-GDR1.

`cicd.yml` has a workaround: the tests run on the image of the same version on Ubuntu 22.04, which crashes less often. It must not stay: it pins the version, so the tests of CI would never see a newer SQL Server 2025.

## Where
`.github/workflows/cicd.yml`, the step "Work around the crash of SQL Server 2025"

## Fix
- [x] The workaround: pull `2025-CU11-GDR1-ubuntu-22.04` before the tests and tag it `2025-latest`. Testcontainers and `docker run` pull an image only when it is not there, so all tests of the job use it: the solution, the packages and the image of the tool.
- [ ] When `2025-latest` is CU12 or later, remove the step. The tags: `https://mcr.microsoft.com/v2/mssql/server/tags/list`; the version of an image is in its label `com.microsoft.version`.

## Done when
- [ ] The step is removed from `cicd.yml`, and CICD is green on `2025-latest`

## Notes
- The crash reports of CI: `Reason: 0x00000002` with `samsrv.dll` and `lsass.exe` in the stack, in two containers that started together, and `Reason: 0x00000006`, `Failed to load LSA`, in one. The image was `2025-latest` of 2026-12-05, 17.0.5075.4.
- The rates in 974, on a runner of GitHub: on Ubuntu 24.04 1.7% of the starts one by one and 8.3% of three at a time, on Ubuntu 22.04 none of 120. Later comments report rare crashes on 22.04 too. So a run can still fail: run the failed job again, nothing is published before the tests.
- The default image of `MsSqlContainerFixtureBuilder` stays `2025-latest`: with CU12 the tag moves to the fixed image without a release of DbLive. Until then a user who meets the crash can pass another image to the constructor.
