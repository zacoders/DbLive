/*
    The previous version of the application still runs after the migration and adds employees. It knows only the old column: the sync trigger
    copies the titles to the new one.
    The titles of existing employees: 20261231120000.old-app-updates-are-synced.test.sql
*/

---------------------------------------------------------
-- Act
---------------------------------------------------------

-- new employees in one statement. The table has no identity: the application gives the ids
insert into employee (employee_id, last_name, first_name, title)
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
select employee_id, title, title as job_title
from (values
    (20001, 'Analyst'),
    (20002, 'Tester'),
    (20003, null) -- without a title
) v (employee_id, title);
