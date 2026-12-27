---
created: 2024-01-19
---
# Variables in SQL scripts

## Idea
A script uses a value that is not known when it is written. DbLive replaces it before the script runs. From GitHub issue #31, with the names of the values as they were proposed there:

```sql
select {{Variables.Var1}}        -- set by the user
select {{Env.SomeEnvVariable}}   -- an environment variable
select {{Sys.BuildNumber}}       -- given by DbLive
```

Today scripts have no variables. `settings.json` is one file for every environment (§14 in `docs/llms/project.txt`), so a value that differs between environments has no place in the project.

## What it touches
- **Change detection.** A code file runs again when its content changes, and an applied migration must not change (§5.4, §6). With the hash of the file as written, a new value of a variable does not run a code file again. With the hash of the text after the replacement, a value that differs between builds runs the file on every deployment and fails the checksum of an applied migration.
- **Tests.** The test database needs values too, and the tests check the scripts with those values, not with the ones of production.
- **Secrets.** A password from an environment variable ends up in the text of a script, and so in an error message or a log.
- **SQL injection and syntax errors.** The text is put into the script as is.

## Open questions
- [ ] Which case needs it? Without one from a real project, a table with the settings of the environment, read by the procedures, does the same in plain SQL.
- [ ] In which scripts: all, or only BeforeDeploy, AfterDeploy and code?
- [ ] What happens with a variable without a value: an error before anything is deployed?
- [ ] The syntax: `{{name}}` of the issue, or `$(name)`, which `sqlcmd` and SSDT use?
