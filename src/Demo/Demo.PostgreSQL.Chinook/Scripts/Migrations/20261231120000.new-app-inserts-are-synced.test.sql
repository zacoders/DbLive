/*
    The new application adds employees. It knows only the new column, while the previous version of the application, still running or back
    after a rollback, reads the old one: the sync trigger copies the titles back.
    The titles of existing employees: 20261231120000.new-app-updates-are-synced.test.sql
*/

---------------------------------------------------------
-- Act
---------------------------------------------------------

-- new employees in one statement. The table has no identity: the application gives the ids
insert into employee (employee_id, last_name, first_name, job_title)
values
    (20001, 'Grant', 'Kate', 'Analyst'),
    (20002, 'Grant', 'Liam', 'Tester'),
    (20003, 'Grant', 'Mia', null);


---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
select employee_id, title, job_title
from employee
where employee_id > 20000;

select 'rows-unordered' as assert;

-- Expected
select employee_id, job_title as title, job_title
from (values
    (20001, 'Analyst'),
    (20002, 'Tester'),
    (20003, null) -- without a title
) v (employee_id, job_title);
