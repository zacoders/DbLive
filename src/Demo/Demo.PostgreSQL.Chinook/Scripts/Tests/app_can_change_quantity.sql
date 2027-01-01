-- Arrange
-- invoice 1 with the lines 1 and 2, one track for 0.99 each: 20260206161536.sample-data.sql

-- Act
-- As the application: the procedure runs with the permissions of its caller, and the tests run as a superuser.
set local role chinook_app;

call change_quantity(1, 3);

-- Assert

-- Actual
select i.total
from invoice_line il
    join invoice i on i.invoice_id = il.invoice_id
where il.invoice_line_id = 1;

select 'rows' as assert;

-- Expected: 3 * 0.99 for line 1 + 0.99 for line 2
select 3.96 as total;
