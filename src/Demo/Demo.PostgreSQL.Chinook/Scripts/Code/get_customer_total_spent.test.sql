-- Arrange
-- customer 2 with 7 invoices: 20260206161536.sample-data.sql

-- Act / Assert

-- Actual
select * from get_customer_total_spent(2);

select 'rows' as assert;

-- Expected: 1.98 + 13.86 + 8.91 + 1.98 + 3.96 + 5.94 + 0.99
select 37.62 as get_customer_total_spent;
