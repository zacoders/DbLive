---
created: 2026-12-25
---
# EF Core owns the tables, DbLive deploys and tests the SQL code

## Idea
A recipe for a project whose tables come from the migrations of EF Core and that also has procedures, functions and views: DbLive has no `Migrations` folder there, deploys `Code/` after the migrations of EF, and runs the SQL tests. A project without `Migrations` is valid today (`docs/llms/files-and-settings.txt` §4).

The test database is the only obstacle: it is built from the scripts of DbLive, so it has no tables of EF. A fixture builder of the user's own applies the migrations of EF first.

Came up 2026-12-25 while working on 0099-05 (chat with the maintainer). It is not part of the main message of DbLive: there the database is developed on its own, here the application owns the tables.

## What was tried
Verified 2026-12-25 with a console program outside the repository: DbLive at 80eaff8, EF Core 10.0.0, .NET 10, SQL Server 2025 in Docker. One table created by a migration of EF, one procedure and two SQL tests in `Code/`:

- `DbLiveTestDatabase.DeployAsync` deployed the procedure over the tables of EF. `CreateDbIfNotExists` leaves the database that EF created.
- The right test passed. The wrong one failed with `[Row 1] Name: expected "Bob", actual "Ann"`.
- The table was empty after the tests: they were rolled back.

```csharp
sealed class EfFixtureBuilder(string server, string scripts) : IDbLiveFixtureBuilder
{
    public async Task<DbLiveBuilder> GetBuilderAsync()
    {
        string cnn = new SqlConnectionStringBuilder(server) { InitialCatalog = "ef-" + Guid.NewGuid() }.ConnectionString;
        await using (AppDb app = new(cnn))
        {
            await app.Database.MigrateAsync();
        }
        return new DbLiveBuilder().SqlServer().SetDbConnection(cnn).SetScriptsFolder(scripts);
    }
    public Assembly GetProjectAssembly() => typeof(EfFixtureBuilder).Assembly;
}
```

The program started its own container: `MsSqlContainerFixtureBuilder` does not give its connection string (`IDbLiveDbConnection` is internal), so the fixture cannot run EF against its database.

Not tried: PostgreSQL, `[SqlFact]` and `[SqlDeployFact]` with such a fixture, scripts embedded in the assembly (`SetProject`).

## Open questions
- [ ] A recipe in the docs only, or also a hook in the container fixture builders that gets the connection string of the new database before the deployment? Without it the user starts the container by hand.
- [ ] Zero downtime: a migration of EF drops and renames columns in the same step as it adds them, and the breaking phase of DbLive does not know about it. Does the recipe say how to split such a migration, or that this setup has no breaking phase for tables?
- [ ] The order in production: the migrations of EF, then DbLive, then the application. One deployer for both, or two steps of the pipeline?
- [ ] Is it worth it? The recipe helps projects that already use EF Core, but it weakens the main message. Take it up when a user asks?

## See also
- `tasks/done/0099-05-database-on-its-own-verified.md`: the main message
- `docs/llms/csharp-api.txt` §11.5 (`IDbLiveFixtureBuilder`), `docs/llms/test-frameworks.txt` §11.6 (`DbLiveTestDatabase`)
