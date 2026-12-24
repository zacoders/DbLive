
-- Expect
-- The error of the act, stated before it: nothing after the error runs. "message" is a part of the text of the error.
select 'error' as expect, 'Quantity must be positive.' as message


-- Act
exec sales.AddOrder @CustomerId = 101, @ProductId = 201, @Quantity = 0, @PricePerUnit = 9.90
