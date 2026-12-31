/*
    The data of the tests of migration 20261231120000: 20261231120000.*.test.sql.
    Runs before the migration, on the tables as the earlier migrations and their breaking scripts left them.
    The sample data has the employees 1-8, so the rows here have ids of their own, and the tests select only them.
*/

-- Adding 5k employees to test migration batches.
insert into employee (employee_id, last_name, first_name, title)
select 1000 + n, 'Generated', 'Employee', 'Title ' || n
from generate_series(1, 5000) n;

-- The employees that the tests check by value.
insert into employee (employee_id, last_name, first_name, title)
values
    (10001, 'Adams', 'Eve', 'Accountant'),
    (10002, 'Baker', 'Bob', 'Buyer'),
    (10003, 'Adams', 'Carl', 'Clerk'),
    (10004, 'Davis', 'Dina', 'Designer'),
    (10005, 'Evans', 'Finn', 'Engineer'),
    (10006, 'Evans', 'Gina', null), -- an employee without a title
    -- ids of 0 and below: a copy that starts from id 1 leaves them out
    (0, 'Fisher', 'Hugo', 'Planner'),
    (-1, 'Fisher', 'Iris', 'Recruiter'),
    (-2, 'Fisher', 'Jack', 'Trainer');
