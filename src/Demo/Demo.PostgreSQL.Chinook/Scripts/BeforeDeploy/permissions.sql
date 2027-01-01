-- The role of the application.
do $$
begin
    if not exists (select from pg_roles where rolname = 'chinook_app') then
        create role chinook_app;
    end if;
exception
    -- A role belongs to the server: the deployment of another database has just created it.
    when duplicate_object or unique_violation then null;
end $$;

-- The tables that exist already. A new database has none yet.
grant select, insert, update, delete on all tables in schema public to chinook_app;

-- The tables that the migrations create, now and in later releases: each gets these permissions when it is created.
alter default privileges in schema public
    grant select, insert, update, delete on tables to chinook_app;
