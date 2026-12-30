-- The data of the tests of migration 20261227120000. Runs before the migration, on the tables as the earlier migrations left them.
-- The sample data is there too, so the rows here have ids of their own, and the test selects only them.
insert into customer (customer_id, first_name, last_name, email, state, country)
values
    (1001, 'Ann', 'Lee', 'ann@example.com', 'WA', 'USA'),
    (1002, 'Bo', 'Berg', 'bo@example.com', null, 'Norway');

insert into invoice (invoice_id, customer_id, invoice_date, billing_state, billing_country, total)
values
    (1001, 1001, '2026-01-01', null, 'USA', 1),    -- no state, the customer has one
    (1002, 1001, '2026-01-01', 'CA', 'USA', 1),    -- has a state
    (1003, 1001, '2026-01-01', null, 'Canada', 1), -- another country
    (1004, 1002, '2026-01-01', null, 'Norway', 1); -- the customer has no state
