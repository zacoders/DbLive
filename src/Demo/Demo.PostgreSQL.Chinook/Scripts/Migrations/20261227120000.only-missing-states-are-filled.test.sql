select invoice_id, billing_state
from invoice
where invoice_id > 1000
order by invoice_id;

-- Assert
select 'rows' as assert;

select *
from (values
    (1001, 'WA'),
    (1002, 'CA'),
    (1003, null),
    (1004, null)
) v (invoice_id, billing_state)
order by invoice_id;
