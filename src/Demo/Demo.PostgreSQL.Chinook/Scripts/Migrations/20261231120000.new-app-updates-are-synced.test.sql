/*
    The new application knows only the new column, while the previous version of the application, still running or back after a rollback,
    reads the old one: the sync trigger copies the changes back.
    Here the titles of existing employees change. New employees: 20261231120000.new-app-inserts-are-synced.test.sql
*/

---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- employees 10001-10006: 20261231120000.setup.test.sql, their titles are copied by 20261231120000.employee-job-title.sql


---------------------------------------------------------
-- Act
---------------------------------------------------------

update employee set job_title = 'Auditor' where employee_id = 10001; -- changed
update employee set job_title = 'BUYER' where employee_id = 10002; -- only the case changes

-- two titles swapped in one statement
update employee set job_title = case employee_id when 10003 then 'Designer' else 'Clerk' end where employee_id in (10003, 10004);

update employee set job_title = null where employee_id = 10005; -- cleared
update employee set job_title = 'Editor' where employee_id = 10006; -- had no title


---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
select employee_id, title, job_title
from employee
where employee_id > 10000;

select 'rows-unordered' as assert;

-- Expected
select employee_id, job_title as title, job_title
from (values
    (10001, 'Auditor'),  -- changed
    (10002, 'BUYER'),    -- changed
    (10003, 'Designer'), -- swapped
    (10004, 'Clerk'),    -- swapped
    (10005, null),       -- cleared
    (10006, 'Editor')    -- had no title
) v (employee_id, job_title);
