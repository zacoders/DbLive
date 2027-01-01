-- Arrange
-- product 2 and its price history: setup.test.sql

declare @DealerDiscount decimal(5, 2) = 0.6 -- 60% hardcoded in the function

-- Act / Assert

-- Actual
select dbo.ufnGetProductDealerPrice(2, '2023-07-01')

select assert = 'rows-with-schema'

-- Expected: 925.00 is the price from 2023-06-01 to 2024-05-31, not the price of today
select cast(925.00 * @DealerDiscount as money)
