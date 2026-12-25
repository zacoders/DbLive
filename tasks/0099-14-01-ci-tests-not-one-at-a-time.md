---
type: bug
priority: medium
created: 2026-12-25
---
# CI runs the test projects in parallel, the comment says one at a time

## Problem
The comment of the step "Test" in `.github/workflows/cicd.yml` says "-m:1: one test project at a time, so one database container at a time", and `done/0096-194-flaky-mssql-drop-tests.md` lists that as done. The command has no `-m:1`: the commit of 0096-194 (64e0d09) added the comment only. So CI still runs the projects in parallel, with what 0096-194 wanted to end: tests that depend on time fail under the load, and a SQL Server container crashes at its start.

## Where
`.github/workflows/cicd.yml`, the step "Test".

## Fix
- [ ] Add `-m:1` to the `dotnet test` command. By the measurement in 0096-194 (24 cores, local) all tests take about twice as long, 177 s instead of 80 s.

## Done when
- [ ] The log of a CI run shows the test projects one after another
