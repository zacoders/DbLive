-- The copy goes through all employees: all of its batches, also those with an id of 0 or below.

---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- the employees of 20261231120000.setup.test.sql


---------------------------------------------------------
-- Act
---------------------------------------------------------
-- 20261231120000.employee-job-title.sql


---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
select employee_id, title, job_title
from employee
where employee_id <= 0
   or employee_id > 10000;

-- the generated employees: counted, not listed
select count(*) as employees, count(*) filter (where job_title = title) as copied
from employee
where last_name = 'Generated';

select 'rows-unordered' as assert;

-- Expected
select employee_id, title, title as job_title
from (values
    (-2, 'Trainer'),
    (-1, 'Recruiter'),
    (0, 'Planner'),
    (10001, 'Accountant'),
    (10002, 'Buyer'),
    (10003, 'Clerk'),
    (10004, 'Designer'),
    (10005, 'Engineer'),
    (10006, null)
) v (employee_id, title);

select 5000 as employees, 5000 as copied;
