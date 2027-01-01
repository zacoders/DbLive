/*
    employee.title becomes job_title
    * new column employee.job_title
    * and a data migration trigger, which keeps both columns equal
    * data migration to the new column

    No step blocks employee for long, whatever its size: a step changes only the metadata, or locks one batch of rows.

    Runs without a transaction of DbLive (20261231120000.employee-job-title.settings.json) and commits by itself.
    One "do" block, alone in its file: PostgreSQL runs a file of several statements in one transaction, and "commit" fails there.
    After a failure the next deployment runs the whole script again, so each step can run twice.
*/
do $do$
declare
    batch_size int := 1000;
    from_id int; -- gets its value after the first commit, see below
    to_id int;
    row_count int;
begin
    -- without a default, so only the metadata changes
    alter table employee add column if not exists job_title varchar(30);

    -- Temporary: keeps both columns equal while the old and the new application run
    create or replace function tmp_employee_sync_job_title() returns trigger
    language plpgsql
    as
    $$
    begin
        if tg_op = 'INSERT' then
            if new.job_title is null then
                new.job_title := new.title; -- the old application, or an employee without a title
            else
                new.title := new.job_title; -- the new application
            end if;

        -- "is distinct from" and not "<>": an application can clear the title, or set it for an employee who has none
        elsif new.job_title is distinct from old.job_title then
            new.title := new.job_title; -- the new application
        elsif new.title is distinct from old.title then
            new.job_title := new.title; -- the old application
        end if;

        return new;
    end;
    $$;

    -- not "create or replace trigger": PostgreSQL 13 does not have it
    drop trigger if exists tmp_employee_sync_job_title on employee;

    create trigger tmp_employee_sync_job_title
    before insert or update on employee
    for each row execute function tmp_employee_sync_job_title();

    -- The column and its trigger appear together, and the lock of "alter table" ends here, before the copy.
    commit;

    -- Initial data migration: copies the existing titles, 1000 employees per batch.
    -- Starts from the smallest id, not from 0: ids can be 0 or negative.
    -- Not in "declare": it runs before "alter table" has waited for the open transactions, and one of them can add a smaller id.
    from_id := (select min(employee_id) from employee);

    loop
        -- the last employee of the batch
        select max(employee_id), count(*) into to_id, row_count
        from (
            select employee_id
            from employee
            where employee_id >= from_id
            order by employee_id
            limit batch_size
        ) b;

        update employee
        set job_title = title
        where employee_id between from_id and to_id
          and job_title is null -- the other rows are copied already, by the trigger or by an earlier run of the script
          and title is not null; -- nothing to copy

        commit; -- each batch locks only its rows, and only until here

        exit when row_count < batch_size;

        -- this employee is done, the next batch only starts from it
        from_id := to_id;
    end loop;
end
$do$;
