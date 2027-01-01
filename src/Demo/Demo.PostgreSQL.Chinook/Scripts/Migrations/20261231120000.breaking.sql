/*
    Breaking Migration:
        * Dropping the temporary data migration trigger and its function
        * Removing title column from employee table

    Runs in one transaction and locks employee, for reads too. Each statement changes only the metadata,
    so the lock is short, whatever the size of the table.

    No "set not null" for job_title: an employee without a title is valid.
    That every title was copied is checked before the release, by the tests of 20261231120000.employee-job-title.sql.
*/
drop trigger tmp_employee_sync_job_title on employee;

drop function tmp_employee_sync_job_title();

alter table employee drop column title;
