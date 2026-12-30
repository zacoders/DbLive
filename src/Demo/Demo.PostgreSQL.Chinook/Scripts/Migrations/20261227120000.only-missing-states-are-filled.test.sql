---------------------------------------------------------
-- Arrange
---------------------------------------------------------
-- invoices 1001-1004 and their customers: 20261227120000.setup.test.sql


---------------------------------------------------------
-- Act
---------------------------------------------------------
-- 20261227120000.fill-billing-state.sql


---------------------------------------------------------
-- Assert
---------------------------------------------------------

-- Actual
select invoice_id, billing_state
from invoice
where invoice_id > 1000
order by invoice_id;

select 'rows' as assert;

-- Expected
select *
from (values
    (1001, 'WA'), -- no state, the customer has one
    (1002, 'CA'), -- has a state
    (1003, null), -- another country
    (1004, null)  -- the customer has no state
) v (invoice_id, billing_state)
order by invoice_id;
