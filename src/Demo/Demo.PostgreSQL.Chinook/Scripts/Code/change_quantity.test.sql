-- Arrange
-- invoice 1 with the lines 1 and 2, one track for 0.99 each: 20260206161536.sample-data.sql

-- Act 
call change_quantity(1, 3);

-- Assert

-- Actual
select i.total, il.quantity
from invoice_line il
    join invoice i on i.invoice_id = il.invoice_id
where il.invoice_line_id = 1;

select 'rows' as assert;

-- Expected: 3 * 0.99 for line 1 + 0.99 for line 2
select 3.96 as total, 3 as quantity;
