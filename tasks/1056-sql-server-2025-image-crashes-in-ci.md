---
type: chore
priority: high
created: 2027-01-01
---
# SQL Server 2025 crashes at its start in CI: run the test projects one at a time

## Problem
Found while working on 1052.

`sqlservr` in the image `mcr.microsoft.com/mssql/server:2025-latest` sometimes crashes at its start, before it accepts a connection. All tests of the project that started the container then fail with `ContainerNotRunningException`, and so does the run. Nothing is published before the tests, so a failed release is only run again, but the release of 3.0.0 needed it too.

It is a defect of the image, reported in [mssql-docker 974](https://github.com/microsoft/mssql-docker/issues/974) and [977](https://github.com/microsoft/mssql-docker/issues/977) with the stacks that we got. The last comment of 974 says that the fix comes in CU12 of SQL Server 2025. On 2027-01-01 the newest image is CU11-GDR1.

`cicd.yml` has a workaround since 2027-01-01: the tests run on the image of the same version on Ubuntu 22.04. It is not enough, the same crash came on it in the release run. And it must not stay: it pins the version, so the tests of CI never see a newer SQL Server 2025.

All attempts of the step "Test" on 2027-01-01 and 2027-01-02:

| Image | Attempts | Failed by the crash |
|---|---|---|
| `2025-latest`, Ubuntu 24.04 | 4 | 2 |
| `2025-CU11-GDR1-ubuntu-22.04`, the workaround | 5 | 3 |

## Where
`.github/workflows/cicd.yml`: the steps "Work around the crash of SQL Server 2025" and "Test"

## Fix
- [x] The workaround: pull `2025-CU11-GDR1-ubuntu-22.04` before the tests and tag it `2025-latest`.
- [x] Run the test projects one at a time: `dotnet test -m:1` in the step "Test". Without it MSBuild runs up to four of them at once on the 4 processors of the runner, and the crashes come with that load, see Notes. Not run in CI yet.
- [ ] Remove the workaround in the same change, or keep it until CU12? Proposal: remove it, so that the tests run on the image that the users of `MsSqlContainerFixtureBuilder` get. Keep it when `-m:1` alone does not help.
- [ ] If the workaround is kept: remove it when `2025-latest` is CU12 or later. The tags: `https://mcr.microsoft.com/v2/mssql/server/tags/list`; the version of an image is in its label `com.microsoft.version`.

## Done when
- [ ] "Test" runs one project at a time, and passes in 5 attempts in a row without a crash of SQL Server
- [ ] The time of the run is compared with the one before: "Test" took 4 to 5 minutes, the whole job 7.5 to 9
- [ ] The step of the workaround is removed from `cicd.yml`

## Notes
- **Two kinds of the crash in our runs:**

  | Run | Image | Containers | After the start | Error |
  |---|---|---|---|---|
  | 53139594445, attempt 1 | Ubuntu 24.04 | `DbLive.MSSQL.Tests` and `DemoMSSQL.Tests`, started in the same second | 2 s | `Reason: 0x00000002`, `samsrv.dll` and `lsass.exe` in the stack |
  | 53141250265, attempt 1 | Ubuntu 24.04 | `DemoMSSQL.MSTest.Tests` | 61 s | `Failed to load LSA: 0xc0070102`, `Reason: 0x00000006` |
  | 53145133979, attempt 1, the release | Ubuntu 22.04 | `DemoMSSQL.MSTest.Tests` | 62 s | the same |
  | 53271168322, attempt 1 | Ubuntu 22.04 | `DemoMSSQL.Tests`, started together with `DbLive.MSSQL.Tests` | 1 s | `Reason: 0x00000002`, `lsasrv.dll` and `lsass.exe` in the stack |
  | 53271168322, attempt 2 | Ubuntu 22.04 | `AdventureWorks.Tests`, started while `DbLive.MSSQL.Tests` and `DemoMSSQL.Tests` ran | 61 s | `Failed to load LSA: 0xc0070102`, `Reason: 0x00000006` |

- The second kind looks like a timeout of one minute: `0x102` is `WAIT_TIMEOUT` of Windows (a guess from the code, not documented). `DemoMSSQL.MSTest.Tests` starts last, while `DbLive.MSSQL.Tests` and `DbLive.Console.Tests` run.
- The rates in 974, on a runner of GitHub with 2 processors: on Ubuntu 24.04 1.7% of the starts one by one and 8.3% of three at a time, on Ubuntu 22.04 none of 120. Later comments report crashes on 22.04 too.
- Verified on 2027-01-02, locally: with `-m:1` a test project starts only after the previous one has ended. So only one SQL Server starts at a time: a project starts one container, and `DbLive.MSSQL.Tests` a second one (`MsSqlContainerFixtureBuilderTests`) when the first is ready. That second start still comes while other tests of the project run.
- The price of `-m:1`: the times of the projects in 53271168322 add up to about 9 minutes, and "Test" took 4. An estimate: alone, a project may be faster than in that run.
- `-m:1` leaves the crashes of a single start. Another way, if they are still too many: start the container again when it crashed, in the fixtures of our tests.
- Testcontainers and `docker run` pull an image only when it is not there. So the tag of the workaround reaches all tests of the job: the solution, the packages and the image of the tool.
- The default image of `MsSqlContainerFixtureBuilder` stays `2025-latest`: with CU12 the tag moves to the fixed image without a release of DbLive. Until then a user who meets the crash can pass another image to the constructor.
