
-- Act: the invoice 1 has the lines 1 and 2, one track for 0.99 each.
call change_quantity(1, 3);

select i.total, il.quantity
from invoice_line il
    join invoice i on i.invoice_id = il.invoice_id
where il.invoice_line_id = 1;

-- Assert
select 'rows' as assert;

select 3.96 as total, 3 as quantity;
